# Integrity plugin

Platform app attestation: a server can tell that a request comes from the genuine app on a genuine device, not from a script
that learned the app's protocol.

| Platform | Service | Library |
|---|---|---|
| Android | Google Play Integrity, Standard API (`com.google.android.play:integrity`) | `libsokol_integrity.so` + Java helper |
| iOS 14+ | Apple App Attest (`DCAppAttestService`, DeviceCheck) | `sokol_integrity.framework` |
| Desktop, Web | none: `Integrity.Available` is false and every call answers `null` at once | — |

## API (`managed/Integrity.cs`)

Call `Integrity.Poll(nowSec)` once a frame on the game thread; every answer (and every time-out, as `null`) arrives there.

```csharp
// Android: once, ahead of the first request (Google: takes a few seconds)
Integrity.Prepare(cloudProjectNumber, ok => { /* "" or null */ });
// Android: a token bound to this request (Play's requestHash, <= 500 chars) - send it with the request;
// the server decodes it with Google (decodeIntegrityToken) and checks requestHash, package, app + device verdicts.
Integrity.Token(requestHash, token => { /* token or null */ });

// iOS, once per install: a key, attested with a one-use challenge from the server (clientDataHash = SHA-256(challenge bytes));
// the server verifies the attestation object against Apple's App Attestation Root CA and keeps the key.
Integrity.GenerateKey(keyId => Integrity.Attest(keyId!, challengeB64, attestationB64 => { /* send to the server */ }));
// iOS, per request: an assertion by that key over SHA-256(clientData's UTF-8 bytes)
Integrity.Token(clientData, assertionB64 => { /* ... */ }, keyId: keyId);
```

`Integrity.LastError` / `LastMessage`: the platform's error of the last failed call (Play's `StandardIntegrityErrorCode`,
`DCError` codes; -999 = time-out).

## Opt-in

```xml
<PropertyGroup>
  <AndroidNativeLibrary_sokol_integrityPath>$(SokolNetHome)/plugins/Integrity/libs/android</AndroidNativeLibrary_sokol_integrityPath>
  <AndroidJavaSource_sokolintegrityPath>$(SokolNetHome)/plugins/Integrity/platform/android/java</AndroidJavaSource_sokolintegrityPath>
  <IOSNativeLibrary_sokol_integrityPath>$(SokolNetHome)/plugins/Integrity/libs/ios/arm64/release</IOSNativeLibrary_sokol_integrityPath>
</PropertyGroup>
<ItemGroup>
  <Compile Include="$(SokolNetHome)/plugins/Integrity/managed/*.cs" />
</ItemGroup>
```
`AllowUnsafeBlocks` must be on.

## Console setup (the app's owner)

- **Google Play:** Play Console → the app → App integrity → link a Google Cloud project and turn on the Play Integrity API. The
  app needs that project's NUMBER (`Prepare`); the server needs a service account of that project to call
  `decodeIntegrityToken`. Only a build installed from Google Play gets `PLAY_RECOGNIZED`.
- **Apple:** development-signed builds use App Attest's development environment (aaguid `appattestdevelop`); App Store and
  TestFlight builds always use production. The `com.apple.developer.devicecheck.appattest-environment` entitlement selects one
  explicitly.

## Build

`scripts/build-android.sh` (NDK, 16 KB aligned 64-bit ABIs), `scripts/build-ios.sh [device|simulator-arm64|simulator-x64|all]`.
Shipped libraries come from CI (`.github/workflows/build-integrity-plugin.yml`), never a local build.
