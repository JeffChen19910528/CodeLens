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
- 只內建一個真實 AI 供應商（OpenAI 相容的 HTTP 端點）；需透過環境變數選擇性啟用，
  離線模式仍是預設行為——詳見下方 [AI 架構](#ai-架構)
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
- **只內建一個真實 AI 供應商**（OpenAI 相容的 HTTP 端點）；未實作 Anthropic
  或其他供應商的 SDK。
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
在執行時都會失敗。這是已知且經驗證的限制，並非疏忽；請改用上方兩種模式之一。

## AI 架構

PIA 的知識圖譜與其後每一份文件，完全僅由靜態分析產生——執行任何指令都不需要
AI 供應商。供應商抽象層（`Pia.AI.IAIProvider`）是真實且可替換的；決定性、
不連網路的 `MockAIProvider` 永遠可作為離線備援，而真實的 HTTP 供應商
（`Pia.AI.OpenAi.OpenAiCompatibleProvider`）則可透過設定啟用（見下方）。
使用 AI 詮釋的指令（`pia interpret`、`pia processes`、`pia understand`，
以及文件套件中的業務語意章節）會使用目前生效的供應商；若未設定供應商，
它們會誠實回報「沒有經過驗證的詮釋結果」，而非憑空捏造。不論使用哪一種供應商，
AI 提出的每一項論述在顯示之前都會對照知識圖譜進行驗證——引用不存在證據的論述
會被降級為 Unknown，絕不會被默默信任；供應商發生錯誤（逾時、HTTP 錯誤、
回應格式錯誤）也絕不會讓分析當機——會降級為同樣誠實的「無法使用」結果，
並附上說明原因的警告。

### 設定真實的 AI 供應商

在執行任何 AI 輔助指令之前，設定下列環境變數：

| 變數                       | 是否必要 | 說明                                                                          |
|---------------------------|----------|-------------------------------------------------------------------------------|
| `PIA_AI_PROVIDER`          | 是       | 設為 `openai` 以啟用真實供應商。未設定（或設為 `none`/`mock`）則維持離線模式。 |
| `PIA_AI_API_KEY`           | 是       | API 憑證。**絕不要**以 CLI 參數傳遞——只會讀取環境變數。                        |
| `PIA_AI_MODEL`             | 是       | 要請求的模型名稱（例如 `gpt-4o-mini`）。                                        |
| `PIA_AI_ENDPOINT`          | 否       | 覆寫預設的 `https://api.openai.com/v1/chat/completions`——可指向 Azure OpenAI 的相容路由，或本機模型伺服器（Ollama、LM Studio、vLLM 等），因為它們使用相同的傳輸格式。 |
| `PIA_AI_TIMEOUT_SECONDS`   | 否       | 每次請求的逾時秒數（預設 60）。                                                 |

```bash
export PIA_AI_PROVIDER=openai
export PIA_AI_API_KEY=sk-...
export PIA_AI_MODEL=gpt-4o-mini
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

若設定了 `PIA_AI_PROVIDER=openai`，但 `PIA_AI_API_KEY` 或 `PIA_AI_MODEL`
缺漏，或值無法辨識，PIA 會印出一行警告到 stderr 並繼續以離線模式執行——
絕不會直接讓指令失敗。API 金鑰絕不會寫入產生的文件、分析 JSON、記錄檔，
或一般 CLI 輸出；它只會作為請求的 `Authorization: Bearer` 標頭傳送。
暫時性的供應商錯誤（速率限制、5xx）最多會重試 3 次，並附有短暫的限定退避時間；
驗證失敗與其他 4xx 錯誤絕不會重試。

### 即時煙霧測試（手動、選擇性執行）

`dotnet test` 絕不會發出真實的網路請求——每一個自動化測試都使用假的
in-process HTTP 處理器或 mock 供應商。若想驗證真實的 `OpenAiCompatibleProvider`
是否能對接實際的 OpenAI 相容端點，請手動執行：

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
