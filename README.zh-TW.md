# PIA — Project Insight Analyzer（專案洞察分析器）

**版本 1.0.0**

[English](README.md) | 繁體中文

PIA 是一個命令列工具，對 C#/SQL 程式碼庫進行以證據為基礎的靜態分析，並從中產生可追溯的文件：
軟體架構文件（SA）、軟體設計文件（SD）、業務流程文件、使用案例、業務規則、循序圖、
實體關聯圖（ERD），以及活動圖。

執行 `pia --version`（或 `-v`）可查看目前已建置/安裝版本的版本號。

> **關於本翻譯**：本文件是 `README.md` 的繁體中文版本，內容與英文版對應，但英文版才是唯一權威版本
> （若兩者有出入，以英文版為準）。CLI 的指令名稱與參數語法（如 `pia package <projectPath>`）
> 一律維持英文，因為那是實際輸入到終端機的內容；設定環境變數 `PIA_LANG=zh-TW` 可讓 CLI 的
> 說明文字（`--help`）與部分核心錯誤訊息（找不到專案路徑、未知指令、格式錯誤等）改用繁體中文顯示，
> 但分析報告本身（掃描結果、各文件產生器輸出的內容）目前仍只支援英文。

## 解決的問題

要理解一個不熟悉的程式碼庫，一個檔案一個檔案地閱讀既慢又容易出錯。PIA 會掃描整個專案，
建立類別、方法、呼叫關係與資料庫結構的靜態知識圖譜（Knowledge Graph），並且只根據這個圖譜
產生文件——絕不單憑 AI 臆測。產生文件中每一項非顯而易見的論述都會被標記為
**Confirmed（已確認）**、**Inferred（推論）** 或 **Unknown（未知）** 三者之一，
並可追溯回特定的檔案、類別、方法或 SQL 陳述式。AI 供應商是選用的，且只會「詮釋」既有的圖譜，
絕不能主張圖譜中不存在的事實（詳見下方 [AI 架構](#ai-架構)）。

## 需求

- .NET 10 SDK
- Windows、Linux 或 macOS（沒有作業系統相依性——純受管理程式碼，無原生/P-Invoke 相依）

## 建置

```bash
dotnet build
```

預期結果：建置成功，0 個警告、0 個錯誤。

## 測試

```bash
dotnet test
```

## 執行

從一個不熟悉的專案到完整文件，最快的路徑：

```bash
dotnet run --project src/Pia.Cli -- package <projectPath> --output <outputDir>
```

這會掃描 `<projectPath>`、執行完整的 C#/SQL 分析流程，並將完整文件套件寫入
`<outputDir>/analysis/documentation-package.txt`（加上 `--format json` 可取得結構化的等效版本）。
可以先試著針對內建範例執行：

```bash
dotnet run --project src/Pia.Cli -- package samples/OrderSystem --output ./pia-output
```

接著開啟 `pia-output/analysis/documentation-package.txt`。內容依序包含：系統總覽、
軟體架構、軟體設計、業務流程、使用案例、業務規則、循序圖、活動圖，以及實體關聯圖——
每一份文件都有自己的 Confirmed/Inferred/Unknown 發現與「證據與可追溯性」章節，
另外還有套件層級的「共享證據」章節，顯示多份文件共同認定的事實。

執行 `dotnet run --project src/Pia.Cli -- --help`（或 `help`/`-h`）可列出所有指令
（設定 `PIA_LANG=zh-TW` 可讓這段說明文字改用繁體中文顯示）。個別文件也可以單獨產生
（`pia sa`、`pia sd`、`pia flow`、`pia usecase`、`pia rules`、`pia sequence`、`pia erd`、
`pia activity`、`pia document`），若只需要其中一項成果即可使用；較低層級的指令
（`pia scan`、`pia analyze`、`pia graph`、`pia structure`、`pia understand`、`pia explain`、
`pia ask`）則用來檢視中間管線階段的結果，供除錯或部分使用。每個文件產生指令都支援
`--format text|json`（預設 `text`）與 `--output <dir>`。

## 輸出目錄結構

```
<outputDir>/
  analysis/
    project.json                    # pia scan
    csharp.json, sql.json,
    dependencies.json, callgraph.json,
    knowledge-graph.json            # pia analyze
    system-understanding.json       # pia structure / pia understand
    documentation.{txt,json}        # pia document
    software-architecture.{txt,json}
    software-design.{txt,json}
    business-flow.{txt,json}
    use-cases.{txt,json}
    business-rules.{txt,json}
    sequence-diagrams.{txt,json}
    erd.{txt,json}
    activity-diagrams.{txt,json}
    documentation-package.{txt,json}  # pia package —完整套件
  graphs/
    dependency.mmd, callgraph.mmd,
    execution-paths.mmd, knowledge-graph.mmd   # pia graph — Mermaid 圖表
```

每個產出檔案都以產生它的指令命名，絕不會與其他指令的輸出衝突。原始分析 JSON
（由 `scan`/`analyze` 產生的 `analysis/*.json`）與面向人類/AI 的文件成果分開存放。

## 支援的功能

- C# 原始碼分析（透過 Roslyn）與 T-SQL 分析（透過 ScriptDom），包含嵌在 C# 字串常值中的 SQL。
- 支援多專案與方案（solution）層級分析：將 PIA 指向一個包含一或多個 `.csproj` 的目錄
  （不論是否有 `.sln`/`.slnx`），它會自動探索每個專案、其 `<ProjectReference>`，
  並將原始碼檔案歸屬到所屬專案；也可以指向沒有任何 `.csproj` 的單一專案目錄
  （例如內建範例），此時會以單一扁平範圍進行分析，行為與過去相同。直接傳入
  `.sln`/`.slnx`/`.csproj` 檔案路徑，效果等同於傳入其所在目錄。
- 支援控制流程證據：`if`/`if-else`/巢狀 `if`/合併點（merge）/`return`/`throw`；
  `while`/`do-while`/`for`/`foreach` 迴圈（進入點、來源有條件式時的條件、主體、
  回邊，以及來源可證明存在時的退出點）；`try`/`catch`（可多個）/`finally`/例外路徑
  （每個 catch 會獨立表示，包含明確宣告時的例外型別/過濾條件）；以及 `switch`
  陳述式/`switch` 運算式/樣式比對（pattern matching）（每個 case 區塊或 arm
  都會獨立表示其精確的 case/樣式/guard 文字，`default`/捨棄樣式 `_` 皆誠實呈現，
  多個標籤共用同一區塊時會合併呈現而非重複捏造）。`continue`/`goto case`/
  `goto default`/`throw` *運算式*（並非 `throw` 陳述式）不會被特別辨識，
  運算式主體成員（`=>`）內部的控制流程也不會被擷取。
- 決定性輸出：相同的原始碼在每次執行都會產生逐位元組相同的 JSON
  （絕不嵌入時間戳記、隨機 ID，或與機器相關的路徑）。

## 目前不支援的功能（本版本刻意排除的範圍）

- C#/SQL 以外的語言（Java、Python、JS/TS 等）
- T-SQL 以外的 SQL 方言（PostgreSQL、MySQL、Oracle）
- Web UI、外掛架構，或互動式圖表編輯
- 不內建任何 AI 供應商 SDK。`Pia.AI.OpenAi.OpenAiCompatibleProvider` 只會說
  OpenAI 相容的 HTTP 傳輸格式——遠端（`openai`）與本機（`local`）兩種供應商
  模式都共用這一個類別；不含任何供應商 SDK，也不會綁定或內嵌任何特定的本機
  模型執行環境（Ollama、LM Studio、vLLM 等）。三種模式皆需透過環境變數選擇性
  啟用，離線模式（`mock`）仍是預設行為——詳見下方 [AI 架構](#ai-架構)
- 不使用 MSBuild 載入專案、不解析 NuGet 套件參考，也不做跨方案（solution）分析；
  專案探索是直接解析 `.csproj`/`.sln`/`.slnx` 內容，而非呼叫 MSBuild

## 已知限制

以下清單刻意力求詳盡且誠實——本文件其他地方不會把這裡列出的限制包裝成「支援」。

- **不支援的 C# 控制流程結構**：`continue`、`goto case`、`goto default`、
  `throw` *運算式*（相對於已支援的 `throw` *陳述式*），以及運算式主體成員（`=>`）
  內的任何結構——控制流程擷取只會走訪區塊（`{ }`）主體。`switch` 也不會進行
  編譯器層級的樣式重疊或窮舉性推理。
- **靜態例外分析是結構性的，而非行為性的**：PIA 會記錄 `try`/`catch`/`finally`
  的存在，以及 `catch` 宣告的例外型別/過濾條件——但絕不會預測執行時是否真的會
  拋出例外，也不會指出 `try` 區塊內哪一行會拋出例外。
- **沒有 MSBuild 整合，也不解析 NuGet 套件參考**：專案探索直接解析
  `.csproj`/`.sln`/`.slnx` 的 XML/文字內容。若專案依賴產生的程式碼、原始碼產生器
  （source generator），或 NuGet 提供的型別，這些型別會顯示為「未解析」，
  而非完整分析。
- **不做跨方案分析**：每一次 `pia` 呼叫只分析一個目錄樹（單一專案或單一探索到的
  方案範圍）——不會關聯兩次個別呼叫的掃描結果。
- **即時 AI 供應商輸出本質上是不穩定的**：不同於每一項決定性的靜態分析成果，
  來自真實 `IAIProvider` 的自然語言詮釋文字並非每次執行都可重現，其正確性也
  取決於所設定的模型。它產生的每一項論述仍會經過證據驗證（詳見
  [AI 架構](#ai-架構)）——不穩定性僅影響文字描述與信心程度的表達，絕不影響
  一項事實是否為真。
- **不支援自包含「單一檔案」發布**（`-p:PublishSingleFile=true`），會在執行時
  導致 C#/SQL 分析失敗（`The value cannot be an empty string`）——原因與可行的
  兩種發布模式請見下方 [發布產物](#發布產物)。
- **只實作了 OpenAI 相容的 HTTP 傳輸格式**（`openai` 與 `local` 兩種模式皆共用）；
  未實作 Anthropic 或其他供應商專屬的 SDK。
- **PIA 不會驗證 `local` 模式的端點是否真的在本機。** `PIA_AI_ENDPOINT`
  就只是一個網址——如果你把 local 模式指向一個遠端位址，PIA 會像 `openai`
  模式一樣照樣連線過去。「本機」描述的是預期的部署方式（在你自己的機器或
  私有網路上執行的 OpenAI 相容伺服器），而不是 PIA 能從網址本身強制驗證的事。
- C#/SQL 以外的語言，以及 T-SQL 以外的 SQL 方言，皆不進行分析（同上）。

## 安全性考量

- **憑證絕不會出現在產生的輸出中。** `AIModelOptions.ApiKey` 已從 JSON 序列化中排除，
  且在 `ToString()` 中會被遮蔽；金鑰只會透過送往設定的 `PIA_AI_ENDPOINT` 的
  `Authorization: Bearer` HTTP 標頭傳送，絕不會寫入 stdout、stderr、例外訊息、
  記錄檔，或任何產生的文件/JSON/套件輸出。這一點由使用假測試金鑰的自動化測試涵蓋
  （`test/Pia.AI.OpenAi.Tests`、`test/Pia.Cli.Tests/AiProviderConfigurationTests.cs`）
  ——絕不使用真實憑證。
- **AI 輸出屬於不可信輸入，而非事實來源。** 已設定的 AI 供應商所回傳的每一項論述，
  在顯示之前都會由 `EvidenceValidator` 對照知識圖譜逐一檢查；引用不存在證據的論述
  （或圖譜中從未提及的資料表/關聯）會被降級為 `Unknown`，而非直接被信任。
  不論設定哪一種供應商，這道信任邊界都相同，也不會因為被分析專案原始碼中的內容，
  或使用者自己在 `pia ask` 問題文字中寫的內容而被削弱。
- **CLI 參數絕不接受任何憑證**——只會讀取環境變數 `PIA_AI_API_KEY`，
  刻意如此設計是為了讓憑證絕不會出現在 shell 歷史紀錄或行程列表中。
- **路徑處理**：產生的輸出檔名（`pia context`/`pia explain`/`pia ask`）
  是由使用者提供的目標/問題文字衍生而來，且每一個非英數字元（包含 `/` 與 `\`）
  都會被替換，因此經過刻意設計的目標字串無法透過路徑穿越（path traversal）
  逃出設定的 `--output` 目錄。
- **格式錯誤的輸入絕不會讓 CLI 當機**：無法解析的 `.cs`/`.sql` 檔、格式錯誤的
  `.csproj`/`.sln`/`.slnx`，或掃描目錄中的隨機二進位資料，都會降級為誠實、
  可能較少（但絕不捏造）的分析結果——Roslyn/ScriptDom 剖析器本身具容錯性，
  且下游每個階段都已能處理缺漏或空白的上游結果。真正的檔案系統或參數層級錯誤
  （無效的 `--output` 路徑、權限不足）會在最上層被攔截，並以單行
  `Error: <訊息>`（設定 `PIA_LANG=zh-TW` 時為 `錯誤：<訊息>`）印出，絕不會顯示原始堆疊追蹤。
- **`src/` 中沒有任何 `Process.Start`/shell 呼叫，也沒有 `BinaryFormatter`
  或不安全的反序列化。** 已於 Phase 7-6 檢查過，並於 Phase 8-10 再次確認。
- **全專案範圍的機密掃描（Phase 8-10）**：`src/`、`test/`、`samples/` 中
  未發現任何 API 金鑰、密碼、私密金鑰，或憑證樣式的字串。專案中唯一看起來像憑證的
  字串，都是清楚標示為假的測試用哨兵值（例如 `sk-test-not-a-real-key-...`），
  用來驗證遮蔽/錯誤處理路徑——絕非真實金鑰。

## 發布產物

PIA 是純受管理的 .NET 主控台應用程式（沒有原生/P-Invoke 相依），因此可以用下列
兩種已驗證可行的方式發布：

```bash
# Framework-dependent（相依框架）：產物最小，目標機器需安裝 .NET 10 執行環境
dotnet publish src/Pia.Cli -c Release -o ./publish

# Self-contained（自包含）、多檔案：產物較大，目標機器不需安裝 .NET 執行環境
dotnet publish src/Pia.Cli -c Release -r <RID> --self-contained true -o ./publish
# <RID> 範例：win-x64、linux-x64、osx-x64、osx-arm64
```

這兩種方式都已在 Phase 8-10 完整驗證過：`--version`、`analyze`、`package`
針對真實專案執行的結果，與透過 `dotnet run`/`dotnet <path>\Pia.Cli.dll` 執行完全一致。

**請勿加上 `-p:PublishSingleFile=true`。** PIA 以 Roslyn 為基礎的 C# 分析，
是透過 `Assembly.Location` 來解析 BCL 參考組件，而在單一檔案封裝內
`Assembly.Location` 一律回傳空字串（這是 .NET 已知的單一檔案發布限制，
發布時會出現 `IL3000` 警告）——在單一檔案發布模式下，每一個分析類指令
在執行時都會失敗。這是已知且經驗證的限制，並非疏忽；請改用上方兩種模式之一
——包括下方的發布腳本，它也絕不會傳入 `PublishSingleFile=true`。

### 預先建置好的發布套件（給非開發者使用）

如果有人給你一個 `pia-1.0.0-win-x64`、`pia-1.0.0-linux-x64`、`pia-1.0.0-osx-x64`，
或 `pia-1.0.0-osx-arm64` 資料夾（或它的壓縮檔），你**不需要**另外安裝
.NET SDK 或 .NET 執行環境——這個資料夾是**自包含（self-contained）**建置版本，
本身已內含執行所需的執行環境。

**Windows：**
1. 把 `pia-1.0.0-win-x64` 資料夾解壓縮／複製到任何位置。
2. 在該資料夾中開啟終端機（命令提示字元或 PowerShell）。
3. 執行 `Pia.Cli.exe --version`——應該會印出 `pia 1.0.0`。接著可執行
   `Pia.Cli.exe --help` 查看完整指令清單。
4. 分析專案：`Pia.Cli.exe package C:\你的專案路徑 --output C:\輸出路徑`。

**Linux：**
1. 把 `pia-1.0.0-linux-x64` 資料夾解壓縮到任何位置。
2. `cd` 進入該資料夾，執行一次 `chmod +x Pia.Cli`（有些解壓縮工具不會保留
   可執行權限位元）。
3. 執行 `./Pia.Cli --version`——應該會印出 `pia 1.0.0`。接著可執行
   `./Pia.Cli --help` 查看完整指令清單。
4. 分析專案：`./Pia.Cli package /你的專案路徑 --output /輸出路徑`。

**macOS：**
1. 把 `pia-1.0.0-osx-x64`（Intel Mac）或 `pia-1.0.0-osx-arm64`
   （Apple Silicon——M1/M2/M3/M4）資料夾解壓縮到任何位置。
2. `cd` 進入該資料夾，執行一次 `chmod +x Pia.Cli`。
3. 若 Gatekeeper 在第一次執行時阻擋（「無法打開，因為無法驗證開發者」），
   可以在 Finder 中對 `Pia.Cli` 按右鍵（或按住 Control 點擊）選擇**打開**一次，
   或執行 `xattr -d com.apple.quarantine ./Pia.Cli`——這個建置版本並未經過
   程式碼簽署（code-signed）或公證（notarized）。
4. 執行 `./Pia.Cli --version`——應該會印出 `pia 1.0.0`。接著可執行
   `./Pia.Cli --help` 查看完整指令清單。
5. 分析專案：`./Pia.Cli package /你的專案路徑 --output /輸出路徑`。

以上所有操作都不需要任何 AI 供應商——每個指令都能完全離線執行
（詳見下方 [AI 架構](#ai-架構)），除非你自己明確設定了供應商。

### 從原始碼建置發布版本：`scripts/release.sh` / `scripts/release.ps1`

本版本庫提供兩個等效的發布建置腳本——你的環境能跑哪一個就用哪一個；
兩者做的事情完全相同（同樣的 `dotnet publish` 呼叫、同樣的產物命名，
同樣的完整性/煙霧測試），也都不會引入任何其他建置工具、安裝程式框架，
或第三方相依套件：

- **`scripts/release.sh`**——Bash。在 Windows 上可透過 Git Bash 或 WSL 執行，
  在 Linux/macOS 上則原生可用。
- **`scripts/release.ps1`**——PowerShell。可直接在 Windows PowerShell 5.1+
  或 PowerShell 7+ 執行，不需要額外安裝任何工具（不需要 Git Bash/WSL）——
  在單純的 Windows 機器上是最自然的選擇。

```bash
# Bash——只驗證工具/設定是否就緒（速度快、不會發布——可以在任何地方安全執行，例如 CI）：
scripts/release.sh --check

# Bash——建置兩個發布目標（需要幾分鐘；每個自包含產物約 100MB）：
scripts/release.sh
```

```powershell
# PowerShell——只驗證工具/設定是否就緒（速度快、不會發布）：
powershell -File scripts\release.ps1 -Check

# PowerShell——建置兩個發布目標：
powershell -File scripts\release.ps1
```

不論使用哪一個腳本，都會依序執行下列步驟，一遇到問題就會立即以明確的方式
失敗（非零結束碼、清楚的 `[release] ERROR: ...` 訊息），而不是產生一個
殘缺或悄悄壞掉的產物：

1. 驗證 `dotnet` 是否在 `PATH` 上。
2. 從 `Directory.Build.props` 讀取版本號——這是**唯一**的版本來源；
   腳本絕不會寫死或重複這個版本號。
3. 以自包含、多檔案模式分別發布 `win-x64`、`linux-x64`、`osx-x64`、`osx-arm64`，
   輸出到各自的 `release/pia-<版本>-<rid>/`。
4. 驗證每個產物資料夾中都存在預期的可執行檔，且沒有任何開發專用或原始碼檔案
   （`CLAUDE.md`、`Skill.md`、`*.cs`、`*.sql`）不小心被打包進去。
5. 執行真實的煙霧測試（`--version`、`--help`、`analyze`、`package`，
   全部針對 `samples/OrderSystem` 執行，並使用離線的 `MockAIProvider`——
   絕不需要，也絕不會用到任何 AI 憑證），但**只會針對與目前主機的作業系統
   及 CPU 架構都相符的那一個產物**執行——因為腳本無法執行另一種作業系統／
   架構的執行檔（例如 osx-x64 版本無法在 Apple Silicon Mac 上執行），
   遇到這種情況時它會明確印出（`Skipping <rid> smoke checks...`），
   而不是假裝已經驗證過。
6. 印出解析出的版本號，以及每個已發布產物資料夾的路徑。

`release/` 輸出目錄與 `bin/`/`obj/` 是隔離的（已加入 `.gitignore`，
每次執行都會先刪除再重新建立），也不需要任何開發者專屬檔案、工作目錄狀態，
或環境設定——只要安裝好 .NET SDK，從一份乾淨的簽出（clean checkout）就能執行。
執行環境獨立性（不需要另外安裝 .NET 執行環境）已透過兩種方式直接驗證：
在 Windows 上從 `PATH` 中移除 `dotnet` 後仍能執行已發布的產物；以及在一個
**完全沒有安裝 .NET** 的 WSL Ubuntu 映像中，直接執行已發布的 `linux-x64`
產物——兩者都能成功執行 `--version`/`--help`/`analyze`/`package`。
決定性則是透過對同一個產物、針對同一個專案執行兩次 `analyze`，並逐位元組
比對產生的 `analysis/*.json` 來驗證（結果完全相同，符合預期——詳見
[支援的功能](#支援的功能)）。但本專案並未宣稱編譯出的執行檔本身具備
逐位元組（byte-for-byte）可重現性——.NET SDK 本身的發布流程並不保證這一點，
本專案也沒有嘗試強制達成它。

macOS 版本（`osx-x64` 與 `osx-arm64` 皆是）**並未經過程式碼簽署或公證**——
Gatekeeper 在第一次執行時會跳出警告；一次性的解決方式請見上方
[預先建置好的發布套件](#預先建置好的發布套件給非開發者使用) macOS 段落。
若要把任一腳本再擴充到其他執行環境識別碼，只需要在它的 RID 清單中加一行
（`release.sh` 是 `RIDS` 陣列，`release.ps1` 是 `$RIDs`）——發布/驗證/
煙霧測試的邏輯已經可以直接套用到任何有快取（或可還原）執行環境套件的 RID。

## AI 架構

PIA 的知識圖譜與其後每一份文件，完全僅由靜態分析產生——執行任何指令都不需要
AI 供應商。供應商抽象層（`Pia.AI.IAIProvider`）是真實且可替換的；決定性、
不連網路的 `MockAIProvider` 永遠可作為離線備援。另外還有兩種模式會透過 HTTP
連線到真實模型，且都共用同一個類別 `Pia.AI.OpenAi.OpenAiCompatibleProvider`——
它只會說 OpenAI 相容的 Chat Completions 傳輸格式，因此實際會連到哪一台伺服器
完全由 `PIA_AI_ENDPOINT` 決定，而不是靠任何供應商專屬的 SDK：

- **`openai`**——遠端的 OpenAI 相容端點（OpenAI 本身、Azure OpenAI 的相容路由，
  或任何其他託管的 OpenAI 相容 API）。需要 API 金鑰。
- **`local`**——你自己架設的 OpenAI 相容端點（例如 Ollama、LM Studio、vLLM、
  llama.cpp 的伺服器，或任何其他有提供 OpenAI 相容 `/chat/completions`
  路由的本機執行環境）。預設不需要 API 金鑰。**PIA 不會內建、安裝，或正式背書
  任何特定的本機執行環境**——你自行提供伺服器與其端點網址，PIA 只會用標準的
  傳輸格式與它溝通。

使用 AI 詮釋的指令（`pia interpret`、`pia processes`、`pia understand`，
以及文件套件中的業務語意章節）會使用目前生效的供應商；若未設定供應商，
它們會誠實回報「沒有經過驗證的詮釋結果」，而非憑空捏造。**不論選擇哪一種
供應商模式，信任邊界都不會改變**：不管答案來自 `mock`、`openai`，還是
`local`——包括在你自己機器上執行的模型——AI 提出的每一項論述在顯示之前，
都會由同一個 `EvidenceValidator` 對照知識圖譜進行驗證。引用不存在證據的論述
會被降級為 Unknown，絕不會被默默信任；供應商發生錯誤（逾時、HTTP 錯誤、
回應格式錯誤、連線被拒）也絕不會讓分析當機，也絕不會自動切換到另一個
供應商——會降級為同樣誠實的「無法使用」結果，並附上說明原因的警告。

### 設定真實的 AI 供應商

**沒有任何設定檔需要開啟。** PIA 只會在程式啟動時從作業系統的環境變數讀取這五項
設定——這個專案裡沒有 `appsettings.json`、沒有 `.env` 檔、也沒有任何
`pia.config` 檔案是給 AI 設定用的。你要直接在終端機（shell）裡設定這些變數，
然後在**同一個終端機視窗/工作階段**執行 `dotnet run`（或編譯後的 `pia`
執行檔）：

- **「這裡」指的是哪裡**：就是你即將輸入 `dotnet run --project src/Pia.Cli --
  ...` 的那個終端機——Git Bash / WSL / macOS / Linux 用 `export 變數=值`
  （如下方所有範例）；Windows PowerShell 用 `$env:變數 = "值"`；Windows
  `cmd.exe` 則用 `set 變數=值`。請依你實際輸入 `dotnet run` 的那個 shell
  選擇對應語法。
- **設定會維持多久**：`export` / `$env:` / `set` 只會套用在目前這個終端機
  工作階段（及其子行程）——關掉終端機（或另外開一個新視窗）設定就會消失，
  下次要用時得重新設定一次。若想要永久生效，可以把 `export`/`$env:` 那幾行
  加進你 shell 自己的啟動檔（bash/zsh 用 `~/.bashrc`/`~/.zshrc`；PowerShell
  用你的 `$PROFILE` 腳本）——這是你 shell 本身的設定方式，不是 PIA 提供或讀取
  的檔案——或者在 Windows 上，透過「系統內容 → 環境變數」設定成永久的
  使用者/系統環境變數，之後每個新開的終端機都會自動套用。
- **`local` 模式的 `PIA_AI_ENDPOINT` 要寫在哪裡**：跟這裡列出的其他變數一樣
  ——是一個環境變數，不是檔案。它就只是一個網址字串，指向你自己已經在跑的
  某個 OpenAI 相容伺服器（Ollama、LM Studio、vLLM 等）——PIA 不會替你安裝、
  啟動或管理那個伺服器；你要先自己把伺服器啟動起來，再透過這個變數告訴 PIA
  它的位址。
- **設定完之後需要重新編譯嗎？** 不需要。這些變數是每次執行 `pia` 時透過
  `Environment.GetEnvironmentVariable` 即時讀取的，並不是編譯進程式裡的——
  設定好變數後直接執行指令即可，這項設定本身不需要任何
  `dotnet build`/`dotnet publish` 步驟才能生效（如果你是為了其他程式碼變更
  才需要重新編譯，那是另一回事）。有一個要注意的地方：如果你在某個終端機
  設定了變數，卻是從**另一個**已經開著的終端機（或 IDE 自己的執行設定、
  或先前就已啟動的背景/服務行程）去執行 `pia`，那個行程是看不到這些變數的
  ——環境變數是在子行程「啟動當下」才會繼承，不會即時同步到其他視窗。請在
  同一個終端機視窗/工作階段裡設定變數並執行 `pia`。

在執行任何 AI 輔助指令之前，設定下列環境變數：

| 變數                       | 是否必要 | 說明                                                                          |
|---------------------------|----------|-------------------------------------------------------------------------------|
| `PIA_AI_PROVIDER`          | 是       | 設為 `openai` 或 `local` 以啟用真實供應商。未設定（或設為 `none`/`mock`）則維持離線模式。 |
| `PIA_AI_API_KEY`           | `openai`：是。`local`：否（選用）。 | 憑證。**絕不要**以 CLI 參數傳遞——只會讀取環境變數。若使用 `local`，僅在你自己的伺服器要求金鑰時才設定；若有設定，仍會像 `openai` 模式一樣以 Bearer 標頭傳送。 |
| `PIA_AI_MODEL`             | 是       | 要請求的模型名稱（`openai` 例如 `gpt-4o-mini`；`local` 則是你本機伺服器所提供的模型名稱，例如 `llama3` 或 `qwen2.5-coder`）。 |
| `PIA_AI_ENDPOINT`          | `openai`：否。`local`：**是**。 | 對 `openai` 而言，可覆寫預設的 `https://api.openai.com/v1/chat/completions`（例如指向 Azure OpenAI 的相容路由）。對 `local` 而言，**沒有預設值**——你必須明確指定自己伺服器的網址；PIA 刻意不去猜測任何特定本機執行環境的連接埠/路徑，這樣才能只綁定傳輸格式，而不綁定任何一家廠商的工具。 |
| `PIA_AI_TIMEOUT_SECONDS`   | 否       | 每次請求的逾時秒數（預設 60）。                                                 |

**下面的程式碼區塊用的是 `bash` 語法（`export 變數=值`）**——在 Git Bash、WSL、
macOS 終端機、Linux shell 裡可以直接照抄使用。但直接貼到 Windows 的
`cmd.exe` 或 PowerShell 裡**是行不通的**——那兩種環境要用各自的語法，
就列在每個 `bash` 區塊後面。請選擇跟你實際輸入指令的終端機相符的那一段，
不要在同一個工作階段裡混用不同語法。

```bash
# 遠端 OpenAI 相容供應商（Git Bash / WSL / macOS / Linux）
export PIA_AI_PROVIDER=openai
export PIA_AI_API_KEY=sk-...
export PIA_AI_MODEL=gpt-4o-mini
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

```powershell
# 遠端 OpenAI 相容供應商（Windows PowerShell）
$env:PIA_AI_PROVIDER = "openai"
$env:PIA_AI_API_KEY = "sk-..."
$env:PIA_AI_MODEL = "gpt-4o-mini"
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

```bat
:: 遠端 OpenAI 相容供應商（Windows cmd.exe）
set PIA_AI_PROVIDER=openai
set PIA_AI_API_KEY=sk-...
set PIA_AI_MODEL=gpt-4o-mini
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

```bash
# 本機 OpenAI 相容供應商——不需要 API 金鑰，也不需要付費給雲端服務。（Git Bash / WSL / macOS / Linux）
# 把 PIA_AI_ENDPOINT 指向你已經在跑的任何 OpenAI 相容伺服器；下面兩個範例分別
# 假設使用 Ollama 與 vLLM 各自的預設連接埠——請依你自己的環境調整。
export PIA_AI_PROVIDER=local
export PIA_AI_MODEL=llama3
export PIA_AI_ENDPOINT=http://localhost:11434/v1/chat/completions   # 例如 Ollama
# export PIA_AI_ENDPOINT=http://localhost:8000/v1/chat/completions  # 例如 vLLM
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

```powershell
# 本機 OpenAI 相容供應商（Windows PowerShell）
$env:PIA_AI_PROVIDER = "local"
$env:PIA_AI_MODEL = "llama3"
$env:PIA_AI_ENDPOINT = "http://localhost:11434/v1/chat/completions"   # 例如 Ollama
# $env:PIA_AI_ENDPOINT = "http://localhost:8000/v1/chat/completions"  # 例如 vLLM
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

```bat
:: 本機 OpenAI 相容供應商（Windows cmd.exe）
set PIA_AI_PROVIDER=local
set PIA_AI_MODEL=llama3
set PIA_AI_ENDPOINT=http://localhost:11434/v1/chat/completions
:: set PIA_AI_ENDPOINT=http://localhost:8000/v1/chat/completions
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

若 `PIA_AI_PROVIDER` 選擇了某個模式，但缺少必要變數
（`openai` 缺 `PIA_AI_API_KEY`/`PIA_AI_MODEL`；`local` 缺
`PIA_AI_MODEL`/`PIA_AI_ENDPOINT`），或供應商名稱無法辨識，
PIA 會印出一行警告到 stderr 並繼續以離線模式執行——絕不會直接讓指令失敗，
也絕不會默默改用另一個供應商（`local` 設定失敗不會退回 `openai`，反之亦然）。
若有設定 API 金鑰，它絕不會寫入產生的文件、分析 JSON、記錄檔，或一般 CLI
輸出；它只會作為請求的 `Authorization: Bearer` 標頭傳送——而在 `local` 模式下，
除非你明確設定 `PIA_AI_API_KEY`，否則這個標頭根本不會出現。暫時性的供應商
錯誤（速率限制、5xx、連線被拒、逾時）最多會重試 3 次，並附有短暫的限定退避
時間；驗證失敗與其他 4xx 錯誤絕不會重試。

### 隱私：本機與遠端的差異

- **`mock`**：完全不會連網路。
- **`local`**：PIA 只會連到你在 `PIA_AI_ENDPOINT` 設定的那個確切網址。若該網址
  指向你自己機器或私有網路上的伺服器，你的原始碼衍生證據（識別項、檔案/行號
  參照——絕不含機密值，見下方）就不會離開那台機器。**但這是你所選網址的結果，
  而不是 PIA 強制保證的事**——如果你在 `PIA_AI_PROVIDER=local` 的情況下，把
  `PIA_AI_ENDPOINT` 設成遠端位址，PIA 會像 `openai` 模式一樣照樣連線過去，
  因為傳輸格式與程式碼完全相同。如果隱私是你使用 `local` 模式的理由，
  請把它指向你自己的機器。
- **`openai`**：會連到設定的遠端端點（OpenAI 或其他託管的 OpenAI 相容 API），
  並傳送請求所建立的證據內容。

不論哪一種模式，`Pia.AI.Context.SecretRedactor` 都會先處理證據文字，才會送進
任何 AI 請求；知識圖譜本身也絕不會攜帶機密值（只有名稱與檔案/行號範圍）——
詳見[安全性考量](#安全性考量)。

### 本機模式疑難排解

- **「PIA_AI_ENDPOINT is not set」**——這是預期行為：`local` 模式沒有預設端點。
  請將它設為你伺服器的 OpenAI 相容 chat-completions 網址。
- **「AI provider call failed」／連線被拒**——設定的本機伺服器沒有在執行，
  或端點/連接埠設錯了。請先確認伺服器確實在該網址上執行且可連線（例如用
  `curl` 測試），再重新執行 PIA。
- **本機伺服器回傳非 OpenAI 格式的回應**——PIA 會回報為格式錯誤警告，而不會
  當機；請確認你的執行環境確實有開放 OpenAI 相容的 `/chat/completions`
  路由（有些執行環境需要特定參數或不同連接埠才會開啟）。
- **看起來 local 模式需要金鑰**——預設不需要。只有在你自己的伺服器強制要求
  金鑰時才需要設定 `PIA_AI_API_KEY`；否則請保持未設定。

### 即時煙霧測試（手動、選擇性執行）

`dotnet test` 絕不會發出真實的網路請求——每一個自動化測試都使用假的
in-process HTTP 處理器或 mock 供應商。若想驗證真實的 `OpenAiCompatibleProvider`
是否能對接實際的 OpenAI 相容端點，請手動執行：

（以下用 `bash` 語法示範——若你在 Windows 上，`export` 那幾行對應的
PowerShell/`cmd.exe` 寫法請參考上方的〈設定真實的 AI 供應商〉章節）

```bash
export PIA_AI_PROVIDER=openai
export PIA_AI_API_KEY=sk-...      # 你自己的憑證——絕不要提交，也絕不要以 CLI 參數傳遞
export PIA_AI_MODEL=gpt-4o-mini   # 或任何你的端點提供的模型
# export PIA_AI_ENDPOINT=...      # 選用：Azure OpenAI 或本機模型伺服器

# 1. 三個專案組成的測試情境是最小的真實多專案案例（建立方式見 CLAUDE.md Phase 8-3，
#    或直接指向你自己硬碟上任何真實的多專案方案）。

# 2. 全系統架構詮釋：
dotnet run --project src/Pia.Cli -- interpret <path>

# 3. 架構層級問題（必須走到系統層級路徑，絕不應回傳「找不到」）：
dotnet run --project src/Pia.Cli -- ask <path> "What is the dependency direction?"

# 4. 針對性依賴問題（必須解析出指定的類別）：
dotnet run --project src/Pia.Cli -- ask <path> "What does <SomeClass> depend on?"

# 5. 完整套件，可看到詮釋結果嵌入在軟體架構文件中：
dotnet run --project src/Pia.Cli -- package <path>
```

**成功的樣子**：每個指令都以 `0` 結束；`interpret` 的「架構總覽」（Architecture
Overview）包含真實、有證據引用的觀察（直接的專案/類別依賴應標示為 **Confirmed**；
像「分層架構」這類樣式標籤應標示為 **Inferred**，絕不應是 Confirmed）；
架構層級的 `ask` 問題能被回答，不會出現「找不到」/目標解析錯誤；
針對性的 `ask` 問題會正確指名你所詢問的類別。**你的 API 金鑰絕不會出現在任何輸出中**
——金鑰該出現的地方只會顯示 `[REDACTED]` 或直接省略，即使發生錯誤，
錯誤訊息中也絕不會出現金鑰。

**若失敗了**：錯誤的金鑰會以驗證警告的形式出現在對應章節的「警告」/「未知」文字中
（絕不會是堆疊追蹤）；無法連線的端點或逾時也會以同樣方式降級處理。
以上兩種情況都是預期中的誠實行為，並非錯誤——周圍的靜態分析輸出完全不受影響。

請勿提交任何憑證，也不要把憑證貼到共用的終端機/聊天視窗——僅在你自己的本機
shell 環境變數中設定，且只在這次手動檢查期間有效即可。

### 手動驗證：本機模式（選擇性執行，需要一個本機的 OpenAI 相容伺服器）

自動化測試絕不需要 Ollama、LM Studio、vLLM，或任何其他外部的本機模型應用程式——
它們改用假的 HTTP 處理器，或是綁定在 loopback 上的真實 `HttpListener`。
如果你手邊有真實的本機 OpenAI 相容執行環境，可以用下列流程驗證真正的
端對端路徑：

（以下用 `bash` 語法示範——若你在 Windows 上，`export` 那幾行對應的
PowerShell/`cmd.exe` 寫法請參考上方的〈設定真實的 AI 供應商〉章節）

```bash
# 1. 啟動你的本機 OpenAI 相容模型伺服器（任何有提供 /v1/chat/completions
#    路由的執行環境皆可），並記下它的網址與提供的模型名稱。

# 2. 設定 PIA 使用本機模式——除非你的伺服器要求金鑰，否則不需要 API 金鑰。
export PIA_AI_PROVIDER=local
export PIA_AI_MODEL=<你的本機模型名稱>
export PIA_AI_ENDPOINT=<你本機伺服器的 OpenAI 相容端點網址>
# export PIA_AI_API_KEY=...   # 只有在你的本機伺服器本身要求金鑰時才設定

# 3. 分析範例專案（純靜態分析，尚未呼叫 AI）：
dotnet run --project src/Pia.Cli -- analyze samples/OrderSystem

# 4. 對本機模型執行全系統架構詮釋：
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem

# 5. 提出一個架構相關的問題：
dotnet run --project src/Pia.Cli -- ask samples/OrderSystem "What does OrderService depend on?"

# 6. 產生軟體架構文件（會嵌入相同的詮釋結果）：
dotnet run --project src/Pia.Cli -- sa samples/OrderSystem
```

**需要確認的事項**：每個指令都以 `0` 結束；`interpret`/`sa` 產生的是來自你
本機模型的真實文字，而不是離線模式的「沒有經過驗證的詮釋結果」預設訊息；
每一項論述仍然標示 Confirmed/Inferred/Unknown 狀態（若本機模型斷言了知識
圖譜不支援的內容，應該會顯示為 Unknown，就跟遠端模型一樣——這是
`EvidenceValidator` 無條件執行的結果，local 模式無法繞過它）；若你有設定
API 金鑰，它絕不會出現在任何輸出中；而且沒有任何網路請求會送到你設定的
`PIA_AI_ENDPOINT` 以外的地方（檢查本機伺服器自己的請求紀錄是確認這點最簡單
的方式）。

## 架構

```
專案原始碼
      ↓
   掃描器（Pia.Scanner）
      ↓
   C# 分析（Pia.Analyzers.CSharp，透過 Roslyn）      SQL 分析（Pia.Analyzers.Sql，透過 ScriptDom）
      ↓                                                        ↓
   依賴關係／呼叫圖（Pia.Analysis.Graph）
      ↓
   知識圖譜（Pia.Analysis.Knowledge）—— 唯一權威的事實圖譜
      ↓
   系統理解（Pia.AI：StructuralDiscovery ＋ 已驗證證據的 AI 詮釋）
      ↓
   文件產生器（Pia.AI.Documentation.*）—— 9 個獨立的產生器
      ↓
   文件套件（Pia.AI.Documentation — Phase 7-5）
      ↓
   工程師
```

控制流程證據走的是另一條較窄的路徑，只在文件層才會匯合：

```
if/if-else 控制流程擷取（Pia.Analyzers.CSharp.ControlFlowExtractor）
      ↓
知識圖譜（ControlFlowNodes/ControlFlowEdges —— 在結構上與 Nodes/Edges 完全分開）
      ↓
StructuralSystemModel（Pia.AI.SystemUnderstanding）
      ↓
活動圖產生器
```

完整、依開發階段（phase）記錄的實作歷史，以及每一層絕不能違反的具體設計規則，
請參閱 `CLAUDE.md`（僅供本機開發使用，未包含在此 GitHub 版本庫中）；
原始產品規格請參閱 `Skill.md`（同樣僅供本機開發使用）。

## 版本庫結構

```
src/
  Pia.Core/               # 模型、介面、設定
  Pia.Scanner/            # 檔案掃描、語言/檔案類型偵測
  Pia.Analyzers.Roslyn/   # 分析器共用的 C# 解析與編譯
  Pia.Analyzers.CSharp/   # 透過 Roslyn 進行的 C# 分析
  Pia.Analyzers.Sql/      # 透過 ScriptDom 進行的 T-SQL 分析
  Pia.Analysis.Graph/     # 依賴關係與呼叫圖
  Pia.Analysis.Knowledge/ # 統一的知識圖譜
  Pia.AI/                 # AI 供應商抽象層、證據驗證、文件產生器
  Pia.AI.OpenAi/          # 真實的、透過 HTTP 的 IAIProvider（OpenAI 相容傳輸格式）
  Pia.Cli/                # `pia` 命令列進入點
test/                     # 每個 src/ 專案對應一個測試專案，另加端對端黃金測試情境
samples/OrderSystem/      # 一個手工建立的小型 C#+SQL 專案，供黃金測試使用
```
