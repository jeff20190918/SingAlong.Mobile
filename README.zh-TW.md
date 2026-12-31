# SingAlong Mobile（繁體中文版）

SingAlong Mobile 是 Android 與 Windows 的開源音樂播放器及歌詞工具，提供繁體中文介面、同步歌詞、歌詞時間校正、封面處理與等化器開關。

目前版本：`0.2.60`

English: [`README.md`](README.md) · 繁體中文

## 下載

請前往 [GitHub Releases](https://github.com/jeff20190918/SingAlong.Mobile/releases) 下載最新套件或原始碼。使用 Windows 免安裝版時，請保留解壓後的完整資料夾；Android APK 需手動安裝，App 不會自動取代自己。

App 可從「設定 → 版本與更新」檢查 GitHub 最新 Release。發現新版本時，會顯示版本說明，確認後開啟對應下載頁。

## 功能

- 播放 MP3、FLAC、APE、WAV、M4A、AAC、OGG；實際格式支援取決於平台解碼器。
- 顯示帶時間的 LRC 歌詞，支援逐行與 KTV 逐字點亮效果。
- 搜尋、貼上、匯入、編輯及儲存歌詞與歌曲封面。
- 校正歌詞時間並儲存為 LRC 檔案。
- Android 與 Windows 均提供播放控制、時間軸、播放倍速及等化器開關。
- Android 桌面小工具會同步目前歌曲與歌詞狀態。
- 檢查 GitHub Releases 更新，不會在背景偷偷下載或取代 App。

## 系統需求

- Windows 10/11 64 位元桌面版。
- Android 裝置手機版。
- 本機建置需要 .NET 9 SDK 與必要的 .NET MAUI workloads。
- 歌曲與歌詞預設留在本機；只有使用搜尋或封面功能時，才會依功能連線至外部服務。

## 從原始碼建置

```powershell
dotnet build .\SingAlong.Mobile.csproj -f net9.0-windows10.0.19041.0 -c Debug -p:WindowsPackageType=None
dotnet build .\SingAlong.Mobile.csproj -f net9.0-android -c Debug -p:AndroidPackageFormat=apk
```

App 版本定義於 [`AppVersion.cs`](AppVersion.cs)，並同步至專案套件版本。版本記錄請見 [`CHANGELOG.md`](CHANGELOG.md) 與 [`CHANGELOG.zh-TW.md`](CHANGELOG.zh-TW.md)。

每次準備發佈程式變更前，請執行 `pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\Increment-Version.ps1`；腳本會將版本最後一碼加一，並同步 Android 與 Windows 套件版本。

## 隱私與授權

本專案不包含歌曲、封面、使用者音樂路徑、裝置資料、私人發佈檔或憑證。使用者選擇的歌曲與歌詞在本機處理；只有使用搜尋或封面功能時，才會連線至對應外部服務。

原始碼採用 [MIT License](LICENSE)，第三方元件請見 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)。

## 貢獻與安全性

- 貢獻指南：[`CONTRIBUTING.zh-TW.md`](CONTRIBUTING.zh-TW.md) · [`CONTRIBUTING.md`](CONTRIBUTING.md)
- 安全性政策：[`SECURITY.zh-TW.md`](SECURITY.zh-TW.md) · [`SECURITY.md`](SECURITY.md)
