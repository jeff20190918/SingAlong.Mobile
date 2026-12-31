# SingAlong Mobile

版本：`0.2.58` · [GitHub Releases](https://github.com/jeff20190918/SingAlong.Mobile/releases)

Android App 與 Windows 測試版。選擇資料夾後只載入歌曲資訊及既有 LRC；選歌不會切換功能畫面。Windows 左上播放、左下搜尋歌詞、右側顯示所選歌曲歌詞與逐行時間工具。Android 分成「音樂播放」及「歌詞搜尋」兩頁，兩頁共用所選歌曲。

在所選歌曲按「搜尋歌詞」後，優先取得帶時間的 LRCLIB 歌詞並存到歌曲旁，不覆蓋既有 LRC。若找到純歌詞，會按歌曲長度平均估時；若找不到，可自行貼入歌詞。播放時會顯示目前歌詞，逐行校正後可存成 LRC。

Android 建置：`dotnet publish .\SingAlong.Mobile.csproj -f net9.0-android -c Release`

Windows 測試：`dotnet run --project .\SingAlong.Mobile.csproj -f net9.0-windows10.0.19041.0`

## 版本與更新

程式設定頁會顯示目前版本，並可檢查 GitHub Releases 的最新版本。檢查更新只會讀取公開版本資訊，不會自動下載或取代程式。

版本變更記錄請見 [`CHANGELOG.md`](CHANGELOG.md)。

Android 選取的資料夾須包含已複製到手機的歌曲。Android 原生播放器支援 MP3、FLAC、WAV、AAC 與 OGG 等常見格式；APE 播放取決於裝置解碼器，若無法播放，需先轉成支援格式才能手動校正。Windows 播放能力也取決於系統解碼器。App 掃描 MP3、FLAC、APE、WAV、M4A、AAC 與 OGG。

## 隱私與授權

本專案不包含歌曲、封面、使用者音樂路徑、裝置資料或私人發佈檔。使用者選擇的音樂檔與歌詞只在本機處理；搜尋歌詞或封面時，才會依功能連線至外部服務。程式碼採用 MIT License，第三方元件授權請見 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)。
