---
name: sokol-deploy-devices
description: >
  Install and launch a Sokol.NET app on real Android phones/tablets (adb) and iPhones/iPads (ios-deploy, devicectl,
  idevicedebug) over USB: list devices, target one by serial/UDID, install keeping the app's data, launch, read logs,
  stop the app, and the per-iOS-version launch route (iOS 16+ via devicectl, iOS 15 and older via idevicedebug). Use
  for any "install / deploy / run / launch / test on the phone / iPhone / device" request.
---

# Installing and launching on Android and iOS devices

Build first (`sokol-build` skill). Two ways to deploy:

- **The builder does it**: add `--install` to the build. Android: `--device <serial>`; iOS: `--ios-device <UDID>`.
  With several devices attached and no id, it picks the FIRST one (`--interactive` asks instead). It installs, then
  launches.
- **By hand** (re-deploy a build you already have, several devices at once): the commands below.

Always name the device explicitly (serial / UDID) and use the USB cable. Wi-Fi deploys are slower and flakier, and
`devicectl` silently picks a Wi-Fi route when one exists.

## Android (adb)

```bash
adb devices -l                                                     # serials + models
adb -s <serial> install -r <project>/output/Android/<type>/<Name>-<type>.apk   # -r: keeps the app's data and grants
adb -s <serial> shell monkey -p <package> -c android.intent.category.LAUNCHER 1  # launch
adb -s <serial> shell am force-stop <package>                      # stop
adb -s <serial> logcat -s <AppTag>:V '*:E'                         # the sokol log goes to logcat
```

- `<package>` = the project's Android application id (`Directory.Build.props`; default `com.sokol.<Name>`). Check with
  `adb -s <serial> shell pm list packages | grep -i <name>`.
- Several phones: one `install -r` per serial, run in parallel; put a timeout on each
  (`perl -e 'alarm 300; exec @ARGV' adb -s <serial> install -r app.apk`), because a phone can hang an install.
- `INSTALL_FAILED_UPDATE_INCOMPATIBLE` = the installed app has another signature: only then uninstall it (its data is
  lost), and ask the user first if it is their phone.
- `INSTALL_FAILED_TEST_ONLY` = a `--device-archs` build: install with `-t`.
- Xiaomi / Redmi / POCO: Developer options → "Install via USB" must be on.
- Don't uninstall to "clean up": a fresh install loses granted permissions (Bluetooth, notifications). The user then
  has to tap them again.

## iOS

Tools: Xcode (`xcrun devicectl`), `brew install ios-deploy libimobiledevice`. On the phone: trust this Mac, and on
iOS 16+ turn on Developer Mode (Settings → Privacy & Security).

```bash
idevice_id -l                                   # UDIDs on the USB cable (the source of truth for "cabled")
ios-deploy -c --no-wifi                         # names + UDIDs over USB
xcrun devicectl list devices                    # CoreDevice's view; iOS 15 phones show as "unavailable" — expected
```

**Install** (any iOS version):
```bash
ios-deploy --id <UDID> --bundle <project>/output/iOS/release/<Name>-release.app --no-wifi
ios-deploy --id <UDID> --exists --bundle_id <bundle.id>          # installed?
```
ios-deploy installs over the cable in about 10 s. `xcrun devicectl device install app --device <UDID> <app>` is the
fallback; it can block for minutes while CoreDevice reports the cabled phone as "connecting".

**Launch**: by iOS version:
```bash
# iOS 16 and newer (CoreDevice):
xcrun devicectl device process launch --device <UDID> <bundle.id>
# iOS 15 and older: CoreDevice can't reach them (CoreDeviceError 1000), debugserver can:
idevicedebug -u <UDID> --detach run <bundle.id>
```
⛔ Never launch with `ios-deploy -m -L` / `--justlaunch` on an old iPhone: it reports success, then the app dies at
start with SIGTRAP (the debugger leaves a trap behind). The builder's own launch tries devicectl, then idevicedebug
(`IOSAppBuilder.TryLaunchViaIdevicedebug`).

**Running? Stop? Logs?**
```bash
xcrun devicectl device info processes --device <UDID> | grep -i <Name>           # iOS 16+
xcrun devicectl device process terminate --device <UDID> --pid <pid>             # iOS 16+
idevicesyslog -u <UDID> -p <Name>                                                # logs, any iOS version
```
**Screenshots: always the app's own, taken with the Sokol.NET API** (`ScreenCapture`, see the sokol-net skill and
`docs/SCREEN_CAPTURE.md`), never `idevicescreenshot` / `adb screencap` / `screencapture`. Pull the PNG from the app's
files afterwards (iOS: `Documents/`, e.g. `ios-deploy --id <UDID> --bundle_id <id> --download=/Documents/x.png --to
<dir>`; Android debug builds: `adb -s <serial> exec-out run-as <package> cat files/x.png > x.png`; release builds:
write it to the app's external files folder, `/sdcard/Android/data/<package>/files/`, and `adb pull` it).

A locked or asleep iPhone suspends the app: launching works, but the app does nothing (no network replies, no
frames) until the screen is on. Ask the user to unlock it, and keep auto-lock off on test phones.

## Talking to the app on the phone (test harnesses)

An app that listens on a TCP port on the device is reached over USB:
- Android: `adb -s <serial> forward tcp:<local> tcp:<device>`.
- iOS: `iproxy <local>:<device> -u <UDID>` (libimobiledevice). Run it in the background and stop it when done.

Use one local port per phone.

## Checklist for "it works on the phones"

1. Record which build each device is running before testing (an old build on one phone makes the result meaningless).
2. Install on EVERY device being tested: Android AND iOS, the oldest iOS included.
3. Launch on each, use the feature for real, look at the app's own screenshots (Sokol.NET `ScreenCapture`), check the
   log for errors.
4. Stop what you started (apps you launched for a check, `iproxy` / `adb forward`), delete temporary screenshots and
   logs.
5. Report per device: model, OS version, what was checked, what was seen.

More: `docs/ANDROID_DEVICE_SELECTION.md`, `docs/ios-device-selection.md`, `docs/MULTI_DEVICE_INSTALL.md`,
`docs/DEVICE_LISTING.md`.
