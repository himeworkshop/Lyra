# Lyra 桌面歌詞

**[直接下載 Lyra.exe（Windows x64）](https://github.com/himeworkshop/Lyra/releases/latest/download/Lyra.exe)** · [版本說明與 SHA-256](https://github.com/himeworkshop/Lyra/releases/latest)

Lyra is a Windows desktop lyrics overlay for Spotify with optional on-device Japanese reading aids. [MIT License](./LICENSE) · [Privacy policy](./PRIVACY.md) · [Code signing policy](./SIGNING.md)

## Code signing policy

目前的 v1.0.0 尚未簽章。Lyra 正在申請 SignPath Foundation 的免費開源簽章。若獲批，將透過 SignPath.io 提交建置成品，由維護者逐次審核。請參閱[簽章政策](./SIGNING.md)與[隱私政策](./PRIVACY.md)。

## 開始使用

免安裝。下載後執行 Lyra.exe，再開啟 Spotify 桌面版播放音樂。首次啟動可選線上查詢或本機歌詞檔。Lyra 只讀取 Spotify 的 Windows 媒體資訊，不控制播放，不需要帳號密碼。

![日文歌詞與平假名標注](./furigana.png)

左上角的四條音柱會在播放和預覽時律動，暫停後靜止。動畫使用預設節奏，不擷取音訊。

## 選擇歌詞來源

- 選「啟用線上歌詞」後，每次切歌會把曲名、歌手、專輯和曲長傳給 [LRCLIB](https://lrclib.net/docs)。歌詞來自該資料庫，可能與 Spotify 顯示的版本不同，也可能缺歌。沒有時間戳時可手動捲動。
- 選「僅使用本機檔案」即可離線使用。播放歌曲後載入 UTF-8 的 .lrc 或 .txt 檔案，大小上限為 1 MB。LRC 跟隨播放進度，TXT 可手動捲動。換歌後要重新選擇檔案。
- 隨時可在設定切換「自動查詢線上歌詞」。程式只在記憶體中保留當前歌詞，不另存聆聽記錄。外觀、位置、時間微調與歌詞來源存於 %LOCALAPPDATA%\LyraDesktop\settings.json。
- 線上模式可按浮窗右上角的放大鏡，以曲名向 LRCLIB 搜尋並手動選擇其他版本。切換歌曲後恢復自動比對。

## 漢字振假名（ひらがな）

預設啟用。日文歌詞的當前行只在漢字上方標示平假名。像「食べる」只在「食」上標「た」，「今日」合讀時則整組標「きょう」。平假名、片假名、英文字母與標點不加標注。振假名和主歌詞同步換行，字級固定為主歌詞的 70%。例如主歌詞 40 px，振假名為 28 px。可在設定關閉「漢字振假名」。

讀音由 Windows 在本機分析，無須另外連線。歌手的特殊唱法、人名和多音漢字可能與自動讀音不同。純英語行會保留原文。沒有時間戳的歌詞可手動捲動。

## 操作

| 想做的事 | 操作方式 |
| --- | --- |
| 調整字體、字級、顏色與透明度 | 在浮窗上按右鍵，或點右上角的滑桿按鈕。變更會立即生效。 |
| 只留文字 | 背景透明度設為 100%，移開滑鼠。移回浮窗時會暫時顯示控制列和底色。 |
| 調整顯示位置及寬度 | 拖曳浮窗，或拉動左右邊緣。 |
| 修正歌詞時間 | 「＋」讓歌詞提早 0.1 秒，「−」延後 0.1 秒。點中間數值歸零。此設定適用於所有曲目。 |
| 讓滑鼠直接點到下方視窗 | 在工作列系統匣的 Lyra 圖示按右鍵，選「滑鼠穿透」。按左鍵或再開一次 Lyra 即恢復。 |
| 試看效果 | 在設定或系統匣選「預覽歌詞」。按 Esc 或選「結束預覽」返回。 |
| 找回視窗 | 再次執行程式，或在系統匣選「移回主螢幕」。 |

適用於本機 Spotify 桌面版。網頁播放器和其他裝置的遠端播放不在偵測範圍。同步需要 Spotify 提供播放時間軸。若 Windows 沒有提供時間軸，會改用可捲動的歌詞。

移除時先結束 Lyra，再刪除執行檔及自己建立的捷徑。若要一併清除偏好設定，可刪除 `%LOCALAPPDATA%\LyraDesktop\settings.json`。

## 授權

Lyra 採用 [MIT 授權](./LICENSE)。本授權適用於 Lyra 專案的程式碼及隨附文件。從外部服務取得的歌詞與第三方商標由各權利人保有權利。

## 建置與測試

Windows x64，使用系統的 .NET Framework 4.8 和 Windows 媒體介面。專案不需還原套件。在 PowerShell 執行以下指令。

~~~powershell
.\build.ps1
.\build.ps1 -Tests
.\Tests.exe
~~~

測試程式的 --web 用 LRCLIB 官方文件的公開範例做網路測試，--jp 以六首固定的 ZUTOMAYO 曲目向 LRCLIB 查詢並統計含漢字歌詞的振假名標注結果，--media 只檢查本機能否偵測 Spotify，--windows 會以隱形視窗檢查 WPF 版面。
