# SingAlong Mobile

SingAlong Mobile is an open-source music player and lyric tool for Android and Windows. It provides Traditional Chinese UI, synchronized lyrics, lyric timing correction, cover-art management, and an equalizer switch.

Current release: `0.2.60`

繁體中文：[`README.zh-TW.md`](README.zh-TW.md) · English

## Download

Download the latest package or source archive from [GitHub Releases](https://github.com/jeff20190918/SingAlong.Mobile/releases). Keep the complete extracted folder together when using the Windows portable build. Android APK installation is manual; the app does not replace itself automatically.

The app can check the latest GitHub Release from **Settings → Version and updates**. When an update is available, it shows the release notes and opens the corresponding download page after confirmation.

## Features

- Play MP3, FLAC, APE, WAV, M4A, AAC, and OGG files when supported by the platform decoder.
- Display synchronized LRC lyrics with line timing and karaoke-style character highlighting.
- Search, paste, import, edit, and save lyrics and cover artwork.
- Correct lyric timing and save the result as an LRC file.
- Use playback controls, seek, playback speed, and equalizer toggle on Android and Windows.
- Share the selected song state with the Android home-screen widget.
- Check GitHub Releases for updates without silently downloading or replacing the app.

## Requirements

- Windows 10/11 64-bit for the desktop build.
- Android device for the mobile build.
- .NET 9 SDK with the required .NET MAUI workloads for local builds.
- Music files and lyric files remain on the local device unless a search or cover-art feature explicitly contacts an external service.

## Build from source

```powershell
dotnet build .\SingAlong.Mobile.csproj -f net9.0-windows10.0.19041.0 -c Debug -p:WindowsPackageType=None
dotnet build .\SingAlong.Mobile.csproj -f net9.0-android -c Debug -p:AndroidPackageFormat=apk
```

The application version is defined in [`AppVersion.cs`](AppVersion.cs) and synchronized with the project package versions. Release history is kept in [`CHANGELOG.md`](CHANGELOG.md) and [`CHANGELOG.zh-TW.md`](CHANGELOG.zh-TW.md).

Before publishing a code change, run `pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\Increment-Version.ps1`. It increments the last version component and synchronizes the Android and Windows package versions.

## Privacy and licenses

The project does not include songs, cover art, user music paths, device data, private release files, or credentials. User-selected music and lyrics are processed locally. External services are contacted only when the related search or artwork feature is used.

The source is licensed under the [MIT License](LICENSE). Third-party notices are listed in [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

## Contributing and security

- Contribution guide: [`CONTRIBUTING.md`](CONTRIBUTING.md) · [`CONTRIBUTING.zh-TW.md`](CONTRIBUTING.zh-TW.md)
- Security policy: [`SECURITY.md`](SECURITY.md) · [`SECURITY.zh-TW.md`](SECURITY.zh-TW.md)
