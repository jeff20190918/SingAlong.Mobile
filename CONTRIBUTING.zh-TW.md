# SingAlong Mobile 貢獻指南

English: [`CONTRIBUTING.md`](CONTRIBUTING.md) · 繁體中文

感謝協助改善 SingAlong Mobile。請讓每個變更聚焦，並清楚描述使用者看得到的結果。

## 建立 Issue 或 Pull Request 前

- 先搜尋既有 Issue，使用最小可重現步驟描述問題。
- 提供作業系統或裝置、App 版本及受影響功能。
- 分開列出已通過的檢查，以及尚未在真機驗證的項目。
- 只提交與變更相關的程式碼、文件及合成測試素材。

請勿提交歌曲、封面、個人音樂路徑、私人截圖、裝置識別資訊、日誌、`bin`、`obj`、`.vs`、`Publish` 或使用者設定檔。

## 本機檢查

每次準備發佈程式變更時，先將版本最後一碼加一：

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\Increment-Version.ps1
```

腳本會同步更新 `AppVersion.cs`、Android version code 及 Windows 套件版本。

依變更的平台執行對應建置：

```powershell
dotnet build .\SingAlong.Mobile.csproj -f net9.0-windows10.0.19041.0 -c Debug -p:WindowsPackageType=None
dotnet build .\SingAlong.Mobile.csproj -f net9.0-android -c Debug -p:AndroidPackageFormat=apk
```

請在 Pull Request 中列出建置結果，以及尚未完成的真機驗證。原始碼應一併保留公開文件與第三方著作權聲明。

提交貢獻即表示同意以本專案 MIT License 提供，並確認你有權提供該內容。
