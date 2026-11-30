# sokol_net — WebSocket, WebRTC data channels and HTTP(S) requests (Android · iOS · macOS · Linux · Windows)

Networking plugin for Sokol.NET apps, built on [libdatachannel](https://github.com/paullouisageneau/libdatachannel)
(v0.24.6) with [Mbed TLS](https://github.com/Mbed-TLS/mbedtls) (3.6 LTS) as its TLS/DTLS backend:

- **WebSocket client** — `ws://` and `wss://` with certificate verification (TLS 1.2).
- **WebRTC data channels** — peer-to-peer over ICE (host / STUN / TURN-over-UDP candidates), reliable-ordered
  or unordered/partially-reliable channels. No audio/video (built with `NO_MEDIA`).
- **HTTP(S) requests** — one-shot HTTP/1.1 `GET` / `POST` / … over `http://` or `https://` (TLS 1.2 / 1.3, certificate
  and host-name verification against the bundled roots), for REST calls on targets where .NET's `HttpClient` cannot do
  TLS (NativeAOT on Android aborts in .NET's crypto).
- **Bundled CA roots** — Mozilla's root store (`certs/cacert.pem`), embedded in the library and returned by
  `sokolnet_ca_bundle()`. Mbed TLS has no system roots of its own, so pass it for every `wss://` connection.

| Platform | Library | Notes |
|---|---|---|
| Android | `libs/android/<abi>/release/libsokol_net.so` | API 26+, c++_static inside, 16 KB page-aligned on arm64-v8a / x86_64 |
| iOS | `libs/ios/<target>/release/sokol_net.framework` | iOS 15.0+ |
| macOS | `libs/macos/<arch>/release/libsokol_net.dylib` | macOS 11.0+ |
| Linux | `libs/linux/<X64\|Arm64>/release/libsokol_net.so` | glibc 2.35+ (built on Ubuntu 22.04); libstdc++ linked in |
| Windows | `libs/windows/<x64\|arm64>/release/sokol_net.dll` | MSVC build; needs the VC++ runtime like `sokol.dll` |
| Web | — | not planned: use the browser's WebSocket / fetch |

Each library exports only libdatachannel's C API (`rtc*`, see `ext/libdatachannel/include/rtc/rtc.h`) and the
`sokolnet_*` helpers and HTTP(S) call (`native/sokol_net.h`, `native/sokol_net_http.c`; `sokolnet_version()` ≥ 2). The C# bindings are in `managed/SokolNet.cs`.

## Model

```csharp
using static SokolNet;

var cfg = new rtcWsConfiguration { caCertificatePemFile = sokolnet_ca_bundle(), connectionTimeoutMs = 10000 };
int ws = rtcCreateWebSocketEx("wss://example.com/socket", cfg);
rtcSetOpenCallback(ws, (IntPtr)(delegate* unmanaged[Cdecl]<int, IntPtr, void>)&OnOpen);
rtcSetMessageCallback(ws, (IntPtr)(delegate* unmanaged[Cdecl]<int, IntPtr, int, IntPtr, void>)&OnMessage);
// … SokolNet.Send(ws, bytes); rtcDeleteWebSocket(ws);
```

HTTP(S) request (one callback, on the request's own thread):

```csharp
var req = new sokolnet_http_request {
    method = methodUtf8, url = urlUtf8,            // "POST", "https://example.com/v2/login"
    headers = headersUtf8,                          // "Authorization: Basic …\r\nContent-Type: application/json\r\n"
    body = (IntPtr)bodyPtr, body_size = bodyLen, timeout_ms = 15000,
    callback = (IntPtr)(delegate* unmanaged[Cdecl]<int, int, IntPtr, int, IntPtr, IntPtr, void>)&OnHttpDone,
};
int id = sokolnet_http_send(req);                   // > 0, or < 0 = not started (no callback)
// OnHttpDone(id, status, body, size, error, user): error == NULL → HTTP status + body (valid during the call only);
// else status 0 and the reason (DNS, connect, TLS, "certificate rejected: …", timeout)
```

The library copies every argument before `sokolnet_http_send` returns. It sends `Connection: close`, joins chunked
bodies, follows no redirects, and gives each request its own thread (meant for occasional REST calls, not bulk
downloads; replies are capped at 32 MB).

⛔ **Threading.** libdatachannel calls every callback on its own threads (ordered per PeerConnection and per
channel). Callbacks must be `[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]` static methods
that copy what they need and hand it to the app's thread (e.g. a `ConcurrentQueue` drained each frame). Never
call `rtcCleanup` from a callback.

Limits of this build, by design of libjuice (libdatachannel's ICE agent):
- **TURN over UDP only.** `turns:` and `?transport=tcp` entries are skipped with a warning. On networks that block
  UDP, use a WebSocket fallback.
- **No ICE restart.** After a network change, create a new PeerConnection.
- TURN credentials are URL-decoded: write a `:` inside a username as `%3A`.

## Integration (consuming app)

1. **Managed sources** — in the app `.csproj` (or `Directory.Build.props`):
   ```xml
   <Compile Include="$(SokolNetHome)/plugins/Net/managed/*.cs">
       <Link>Plugins\Net\%(Filename)%(Extension)</Link>
   </Compile>
   ```
   The bindings compile for `__ANDROID__`, `__IOS__`, `__MACOS__`, `__LINUX__` and `__WINDOWS__`; other builds get nothing. The project needs
   `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` for the function-pointer callbacks.
2. **`Directory.Build.props`** — native library paths for the APK / app bundle:
   ```xml
   <PropertyGroup>
      <AndroidNativeLibrary_sokol_netPath>../../plugins/Net/libs/android</AndroidNativeLibrary_sokol_netPath>
      <IOSNativeLibrary_sokol_netPath>../../plugins/Net/libs/ios/arm64/release</IOSNativeLibrary_sokol_netPath>
   </PropertyGroup>
   ```
3. **macOS / Linux / Windows** — copy `libs/macos/$(OSArch)/release/libsokol_net.dylib`,
   `libs/linux/$(OSArch)/release/libsokol_net.so` or `libs/windows/$(OSArch)/release/sokol_net.dll` next to the
   executable in the app's `CopyCustomContent*` targets (as for the other plugins). Linux folder names match
   `$(OSArch)` exactly (`X64`, `Arm64`): Linux paths are case-sensitive.
4. **Android** — the app needs the `INTERNET` permission.

## Building

```bash
git submodule update --init --recursive ext/libdatachannel ext/mbedtls
./plugins/Net/scripts/build-macos.sh   [arm64|x86_64|all]
./plugins/Net/scripts/build-ios.sh     [device|simulator-arm64|simulator-x64|all]
ANDROID_NDK=/path/to/ndk ./plugins/Net/scripts/build-android.sh [abi…]
./plugins/Net/scripts/build-linux.sh                 # the machine's own architecture (x86_64 or aarch64)
./plugins/Net/scripts/build-windows.sh [x64|arm64]   # Git Bash inside an MSVC developer environment, cmake + ninja
```

`SOKOLNET_BUILD_TEST=ON` also builds `sokol_net_test` (native/test/), a smoke test of the HTTP(S) call against real
servers; CI runs it on Linux x64 / arm64 and Windows x64.

The scripts build Mbed TLS and libdatachannel as static libraries (in `$SOKOLNET_BUILD_DIR`, default
`$TMPDIR/sokol-net-build`), then link them with `native/` into the one library above. The shipped libraries are
built by CI (`.github/workflows/build-net-plugin.yml`).

- `native/mbedtls_user_config.h` — the Mbed TLS options libdatachannel needs (DTLS-SRTP, threading); used for both
  builds so they agree. Windows uses `MBEDTLS_THREADING_ALT` (`threading_alt.h`, SRW locks in `sokol_net_win.c`,
  installed when the DLL loads); the Windows exports are a `.def` generated from `rtc.h` (minus the media API).
- `patches/*.patch` — applied to `ext/libdatachannel` for the build and reverted afterwards (the submodule stays
  clean). `0001` exposes `caCertificatePemFile` in `rtcWsConfiguration` (the C API had no way to pass CA roots).
- `certs/cacert.pem` — Mozilla's CA certificates as extracted by the curl project (https://curl.se/docs/caextract.html).
  Update it from there, check its published SHA-256, and rebuild.

## Licences

| Component | Licence |
|---|---|
| libdatachannel, libjuice | MPL-2.0 |
| usrsctp | BSD-3-Clause |
| Mbed TLS | Apache-2.0 |
| plog, nlohmann/json | MIT |
| `certs/cacert.pem` (Mozilla CA certificate data) | MPL-2.0 |

Apps shipping this plugin must include these notices. The source of every MPL-2.0 file, including the patch in
`patches/`, is available in this repository and upstream.
