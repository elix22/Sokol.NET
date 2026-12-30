# sokol_gamepad — game controllers (Android · iOS · macOS · Windows · Linux · Web)

PlayStation, Xbox, Switch Pro and other controllers, by Bluetooth or cable, behind one C# class: sticks, analog triggers, buttons, connecting and disconnecting, rumble, battery. Up to four at once.

| Platform | Through | Rumble | Battery |
|---|---|---|---|
| Android 8+ | `InputDevice`, at the window's callback | both motors from Android 12 on, before it one strength for both | from Android 12 on |
| iOS 15+, macOS | GameController, CoreHaptics | both motors | yes |
| Windows | XInput; DualShock 4 and DualSense by HID | both motors | Xbox controllers on batteries, PlayStation |
| Linux | evdev (`/dev/input`) | both motors | where the kernel's driver tells |
| Web | Gamepad API | where the browser has `playEffect` | no |

## Use

```csharp
Gamepad.Init();                                   // once, on the thread that draws
Gamepad.Connected += slot => { ... };             // and Disconnected

Gamepad.Update();                                 // once a frame
int slot = Gamepad.First;                         // the first connected controller, or -1
PadState pad = Gamepad.Get(slot);                 // all zero when there is none
Vector2 move = Gamepad.Dead(pad.LeftStick);       // without the small values a stick shows at rest
float gas = pad.RightTrigger;                     // 0 to 1
if (Gamepad.Pressed(slot, PadButton.South)) ...   // PlayStation cross, Xbox A
Gamepad.Rumble(slot, 0.8f, 0.2f, 0.3f);           // heavy motor, light motor, seconds
```

- Buttons are named by their **place** (`South`, `East`, `West`, `North`), as letters and signs differ by maker. `pad.Kind` and `pad.IsPlayStation` say which signs to show.
- Up and right are positive on the sticks.
- `Rumble` replaces what still runs. Every call goes to the controller, so call it when the strength changes, not every frame.
- Where there is no backend, `Gamepad.Supported` is false and every slot is empty: callers need no `#if`.

`examples/gamepad` shows everything a controller sends; its L2 and R2 shake it.

## Add it to an app

1. `Directory.Build.props`:

   ```xml
   <ItemGroup>
      <Compile Include="../../plugins/Gamepad/managed/*.cs"><Link>Plugins\Gamepad\%(Filename)%(Extension)</Link></Compile>
   </ItemGroup>
   <PropertyGroup>
      <AndroidNativeLibrary_sokol_gamepadPath>../../plugins/Gamepad/libs/android</AndroidNativeLibrary_sokol_gamepadPath>
      <AndroidJavaSource_sokolgamepadPath>../../plugins/Gamepad/platform/android/java</AndroidJavaSource_sokolgamepadPath>
      <IOSNativeLibrary_sokol_gamepadPath>../../plugins/Gamepad/libs/ios/arm64/release</IOSNativeLibrary_sokol_gamepadPath>
   </PropertyGroup>
   ```

2. The app's `.csproj`: define `__MACOS__`, `__WINDOWS__` or `__LINUX__` on the desktop, and copy the native library next to the executable in the `CopyCustomContent*` targets. See `examples/gamepad/gamepad.csproj`.

3. The app's web `.csproj`:

   ```xml
   <NativeFileReference Include="$(SokolNetHome)/plugins/Gamepad/libs/emscripten/x86/release/sokol_gamepad.a" />
   ```

No permissions are needed.

## Good to know

- **Web**: browsers show a controller to the page only after a button on it was pressed there.
- **Android** needs a `sokol_app.h` that leaves joystick events alone; older ones took a stick for a finger on the screen.
- **Linux**: the user must be allowed to read `/dev/input/event*`; desktop systems grant this for controllers to whoever sits at the screen.
- The maker's button (`Guide`) is kept by most systems for themselves, and the touchpad's press is not told everywhere.

## Layout

```
managed/   Gamepad.cs (public API)  SokolGamepad.cs (P/Invoke)
native/    sokol_gamepad.h (C ABI)  _android.c  _apple.m  _windows.c  _linux.c  _web.c  _sony.h (PlayStation HID reports, for Windows)
platform/android/java/com/sokol/gamepad/SokolGamepad.java
scripts/   build-android.sh  build-ios.sh  build-macos.sh  build-linux.sh  build-web.sh  build-windows.ps1
libs/      prebuilt outputs
```
