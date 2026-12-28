package com.sokol.notifications;

import android.content.Context;

import androidx.annotation.NonNull;
import androidx.work.Data;
import androidx.work.Worker;
import androidx.work.WorkerParameters;

/**
 * Posts one scheduled notification. Runs in the app process, possibly started for this alone (no
 * activity, no native code): everything it needs is in the request's input Data.
 */
public final class SokolNotificationWorker extends Worker {

    public SokolNotificationWorker(@NonNull Context context, @NonNull WorkerParameters params) {
        super(context, params);
    }

    @NonNull
    @Override
    public Result doWork() {
        Data d = getInputData();
        Context c = getApplicationContext();
        int id = d.getInt("id", 0);
        // The app also has an alarm for it (SokolNotificationAlarm): shown by the first of the two.
        boolean timely = d.getBoolean("timely", false);
        if (timely && !SokolNotificationAlarm.claim(c, id, d.getLong("fire", 0))) return Result.success();
        // Doze or a battery saver may have run this late: past its expiry it is dropped.
        SokolNotifications.postInTime(c, id, d.getLong("expire", 0), d.getString("title"),
            d.getString("body"), d.getString("channel"), d.getString("icon"));
        if (timely) SokolNotificationAlarm.arm(c);
        return Result.success();
    }
}
