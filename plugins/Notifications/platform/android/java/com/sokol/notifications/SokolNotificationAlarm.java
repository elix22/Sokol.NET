package com.sokol.notifications;

import android.app.AlarmManager;
import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;

import androidx.work.WorkManager;

import org.json.JSONException;
import org.json.JSONObject;

/**
 * Opt-in: notifications close to their time also while the device sleeps (Doze), for reminders that
 * matter. An app opts in by declaring this receiver in its manifest (README, "On time on Android");
 * without it nothing here runs and scheduling is WorkManager alone.
 *
 * With it each notification is scheduled twice: as WorkManager work, as always (it survives a
 * reboot), and through ONE AlarmManager alarm for the soonest of them. Whichever comes first posts
 * it, once ({@link #claim}).
 *
 * The alarm needs no permission, so it is an inexact one: Android may deliver it late by up to 75 %
 * of the time that was left when it was set (at most an hour since Android 12). It is therefore set
 * so that even the latest delivery is not after the notification's time, and set again from there;
 * each step leaves less than half, and the last one, a few minutes ahead, is late by 3 minutes at
 * most. That takes about five alarms in the last hour, within the seven an hour a sleeping device
 * allows an app.
 */
public final class SokolNotificationAlarm extends BroadcastReceiver {

    private static final String ACTION = "com.sokol.notifications.ALARM";
    private static final String PREFS  = "sokolnotify";   // id -> the notification still to be shown (JSON)
    private static final long DIRECT_MS = 4 * 60_000L;    // this near, the alarm is set for the time itself
    private static final long HOUR_MS   = 60 * 60_000L;

    @Override
    public void onReceive(Context c, Intent intent) {
        // The alarm, or BOOT_COMPLETED (a reboot clears every alarm).
        long now = System.currentTimeMillis();
        for (String key : prefs(c).getAll().keySet()) {
            JSONObject n = read(c, key);
            if (n == null || n.optLong("fire") * 1000L > now) continue;
            int id = Integer.parseInt(key);
            if (!claim(c, id, n.optLong("fire"))) continue;
            WorkManager.getInstance(c).cancelUniqueWork(SokolNotifications.TAG + "-" + id);
            SokolNotifications.postInTime(c, id, n.optLong("expire"), n.optString("title"), n.optString("body"),
                n.optString("channel"), n.optString("icon"));
        }
        arm(c);
    }

    /** True when the app declares this receiver. */
    static boolean on(Context c) {
        try {
            c.getPackageManager().getReceiverInfo(new ComponentName(c, SokolNotificationAlarm.class), 0);
            return true;
        } catch (PackageManager.NameNotFoundException e) {
            return false;
        }
    }

    static void add(Context c, int id, long fire, long expire, String title, String body, String channel, String icon) {
        try {
            JSONObject n = new JSONObject().put("fire", fire).put("expire", expire).put("title", title)
                .put("body", body).put("channel", channel).put("icon", icon);
            prefs(c).edit().putString(String.valueOf(id), n.toString()).apply();
        } catch (JSONException e) {
            return;   // the work shows it
        }
        arm(c);
    }

    static void remove(Context c, int id) { prefs(c).edit().remove(String.valueOf(id)).apply(); arm(c); }
    static void removeAll(Context c)      { prefs(c).edit().clear().apply(); arm(c); }

    /** The right to show notification id of this time: true for the first who asks, the alarm or the work. */
    static synchronized boolean claim(Context c, int id, long fire) {
        String key = String.valueOf(id);
        JSONObject n = read(c, key);
        if (n == null || n.optLong("fire") != fire) return false;
        prefs(c).edit().remove(key).commit();
        return true;
    }

    /** Sets the alarm for the soonest notification, or clears it when none is left. */
    static void arm(Context c) {
        AlarmManager am = c.getSystemService(AlarmManager.class);
        if (am == null) return;
        PendingIntent pi = PendingIntent.getBroadcast(c, 0,
            new Intent(c, SokolNotificationAlarm.class).setAction(ACTION),
            PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
        long next = Long.MAX_VALUE;
        for (String key : prefs(c).getAll().keySet()) {
            JSONObject n = read(c, key);
            if (n != null) next = Math.min(next, n.optLong("fire") * 1000L);
        }
        if (next == Long.MAX_VALUE) { am.cancel(pi); return; }
        long now = System.currentTimeMillis(), left = next - now;
        long at = left <= DIRECT_MS ? next : now + (long) (left / 1.75);
        // Since Android 12 the delay is an hour at most, so a far one needs no early steps.
        if (android.os.Build.VERSION.SDK_INT >= 31 && left > 2 * HOUR_MS) at = next - HOUR_MS;
        am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, at, pi);
    }

    private static SharedPreferences prefs(Context c) { return c.getSharedPreferences(PREFS, Context.MODE_PRIVATE); }

    private static JSONObject read(Context c, String key) {
        String s = prefs(c).getString(key, null);
        try { return s == null ? null : new JSONObject(s); } catch (JSONException e) { return null; }
    }
}
