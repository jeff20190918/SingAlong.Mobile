# Contributing to SingAlong Mobile

繁體中文：[`CONTRIBUTING.zh-TW.md`](CONTRIBUTING.zh-TW.md) · English

Thank you for helping improve SingAlong Mobile. Please keep each change focused and describe the user-facing result.

## Before opening an issue or pull request

- Search existing issues first and describe the problem with the smallest reproducible steps.
- Include the operating system or device, app version, and the affected feature.
- Separate checks that passed from behavior that was not tested on a real device.
- Submit only code, documentation, and synthetic test material related to the change.

Do not submit songs, cover art, personal music paths, private screenshots, device identifiers, logs, `bin`, `obj`, `.vs`, `Publish`, or user settings.

## Local validation

For each code change prepared for release, increment the final version component first:

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\Increment-Version.ps1
```

The script updates `AppVersion.cs`, the Android version code, and the Windows package version together.

Run the build that matches the changed platform:

```powershell
dotnet build .\SingAlong.Mobile.csproj -f net9.0-windows10.0.19041.0 -c Debug -p:WindowsPackageType=None
dotnet build .\SingAlong.Mobile.csproj -f net9.0-android -c Debug -p:AndroidPackageFormat=apk
```

Please report build results and any missing real-device validation in the pull request. Keep public documentation and third-party copyright notices with the source.

By submitting a contribution, you agree to provide it under the project's MIT License and confirm that you have the right to do so.
