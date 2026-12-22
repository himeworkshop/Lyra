# Privacy policy · 隱私政策

## Lyra 在本機處理的資料

Lyra 從 Windows 取得 Spotify 桌面版的曲名、歌手、專輯、曲長、播放狀態和時間軸，讓歌詞跟隨播放。Lyra 不錄音，不要求 Spotify 帳號密碼，也不收集使用統計。日文振假名使用 Windows 的本機讀音分析功能。

本機歌詞檔只在電腦上讀取。Lyra 不會上傳檔案內容或路徑，也不會另存歌詞和收聽歷史。外觀、位置、時間微調與來源偏好儲存在 `%LOCALAPPDATA%\LyraDesktop\settings.json`。結束程式後刪除該檔案即可重設。

## 選擇線上歌詞時

首次啟動可選擇「僅使用本機檔案」。只有啟用「自動查詢線上歌詞」時，Lyra 才會透過 HTTPS 向 [LRCLIB](https://lrclib.net/) 傳送查詢。自動查詢可能包含曲名、歌手、專輯及曲長。手動搜尋會傳送你輸入的曲名。LRCLIB 可收到 IP 位址、用戶端識別、查詢網址及時間，詳見 [LRCLIB 隱私政策](https://lrclib.net/privacy)。關閉設定中的線上查詢即可停止後續請求。

## English

Lyra reads Spotify track metadata and playback timing from Windows. It does not record audio, request Spotify credentials, collect analytics or write a listening history. Local lyric files and their paths stay on the device. Japanese readings are generated on the device. Preferences are stored in the settings file above. To reset them, exit Lyra and delete that file.

Online lookup is opt-in. When enabled, Lyra sends track title, artist, album and duration as needed to LRCLIB over HTTPS. Manual searches send the title entered by the user. LRCLIB may log the IP address, user agent, request URL and time under its [privacy policy](https://lrclib.net/privacy). Select local files at first launch or turn off automatic online lookup in settings to prevent further requests.

For questions about Lyra, open a [GitHub issue](https://github.com/himeworkshop/Lyra/issues). Issues are public. Please omit identifying information and listening history.
