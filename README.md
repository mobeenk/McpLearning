# Learn MCP with .NET and local Ollama

Two small .NET 10 console projects, using the official MCP C# SDK:

- **McpServer** provides `add_numbers`, `get_store_hours`, `search_web`, `list_database_tables`, and `query_database`.
- **OllamaChat** is the host application. It contains an MCP client and talks to Ollama or an OpenAI-compatible chat-completions service.

The default local configuration needs no API key or cloud LLM. A database is optional and only needed for the Northwind tools; no frontend is needed.
The default model is `mcp-learning-llama3.2`, a separate local configuration
that reuses your already-installed `llama3.2:3b` weights.
NuGet packages require internet during the initial restore. The model runs locally,
but web searches require internet and send the search phrase to Bing.
Avoid putting sensitive information in search requests.

## Start

Open PowerShell:

```powershell
Set-Location 'D:\AI Course\McpLearning'
ollama create mcp-learning-llama3.2 -f .\Modelfile
dotnet build .\McpLearning.slnx
dotnet exec --runtimeconfig .\McpServer\bin\Debug\net10.0\McpServer.runtimeconfig.json --depsfile .\McpServer\bin\Debug\net10.0\McpServer.deps.json .\McpServer\bin\Debug\net10.0\Microsoft.Playwright.dll install chromium
dotnet run --project .\OllamaChat
```

By default, Ollama must be running at `http://localhost:11434`. If it is not
running, start the Ollama desktop app, or run `ollama serve` in another terminal.
The client automatically starts and stops the MCP server subprocess.
Do not run the server manually for this demo.
The `ollama create` command only needs running once, or after editing the
Modelfile. It does not alter your original model or download new weights.
The `dotnet exec` command downloads a separate Chromium browser for web search;
run it once after the build, and again if the Playwright package is upgraded.

### Why a separate model configuration?

Your installed Llama 3.2 template explicitly demands a function call whenever
tools are supplied, even for a greeting. That defeats optional tool use.
[Modelfile](Modelfile) replaces that template with instructions that permit
either a genuine tool call or a normal answer. This is Ollama prompt formatting,
not a change to MCP, not model training, and not keyword routing in C#.
Ollama still parses the model's output into native `tool_calls`.

Try these prompts:

| Prompt | Intended behavior |
| --- | --- |
| `What is 17 plus 25?` | Model requests `add_numbers`; answer is 42. |
| `When does Learning Bookshop open on Saturday?` | Model requests `get_store_hours`; answer uses fictional demo hours. |
| `Search the web for Kubernetes and tell me what it is.` | Model can request `search_web` and answer using search snippets and links. |
| `Say hello in one sentence.` | Model answers directly; no tool call. |
| `What is MCP? Explain simply.` | Model answers from its knowledge; no tool needed. |

Commands: `/tools` shows the schemas, `/reset` clears conversation history,
and `/exit` exits. Ctrl+C cancels. Use `/reset` when comparing prompts independently;
the model can answer from a tool result already present in the conversation.

### LLM settings

To customize settings, copy `OllamaChat\appsettings.example.json` to
`OllamaChat\appsettings.json` and edit the copy. Without the copy, the example
provides the default local Ollama configuration. Set `provider` to `OpenAI` or to
the name of any Ollama-style section (`Ollama`, or your own such as `gptoss20b`);
only the selected section is used. Ollama-style sections use `endpoint`, `model`,
`timeoutSeconds`, `temperature`, and `numPredict` (maximum generated tokens).
To switch models without editing the file, run with `--provider SECTION`:

```powershell
dotnet run --project .\OllamaChat -- --provider Ollama
dotnet run --project .\OllamaChat -- --provider gptoss20b
```

For an OpenAI-compatible service, set `provider` to `OpenAI` and fill in the
`OpenAI` section. Its `endpoint` is the full HTTPS chat-completions URL;
`apiKey` is sent as `Authorization: Bearer <key>`, and `maxTokens` is sent as
`max_tokens`. The model and service must support OpenAI-compatible tool calls.

`appsettings.json` is ignored by Git to reduce accidental commits of your key,
but the key remains plaintext on disk and is copied into build and publish
outputs. Restrict access to those files and never share or commit them. The
remote provider receives conversation history, tool schemas, and tool results.

The selected settings file is copied to the build output; the application loads
that copy relative to its executable, regardless of the working directory.
Rebuild after changing source settings. Invalid or missing selected settings
cause a startup error. `--self-test` uses mock LLM responses and does not require
the settings file or a running LLM.

One-shot mode and a temporary model override:

```powershell
dotnet run --project .\OllamaChat -- --prompt 'What is 17 plus 25?'
dotnet run --project .\OllamaChat -- --model 'mcp-learning-llama3.2'
```

`--model` overrides the model in the settings file for that run.
Do not select an embedding-only model or a model without tool support.
You can also try `--model 'llama3.2:3b'` to observe the stock template's
unnecessary tool calls. Small local models can sometimes choose the wrong tool or skip one. Tool
descriptions and the system prompt guide them; MCP itself does not decide.
This application deliberately does not use keyword matching or pretend that
plain text resembling a function call is a real tool call.

## Northwind LocalDB tools (Windows)

The tools connect to `(localdb)\MSSQLLocalDB`, database `Northwind`, with Windows
Authentication. Other tools still work when Northwind is not installed.

For a **new** Northwind database, download Microsoft's sample script to a temporary
file, then run these commands from the repository root. Do not run the sample
script against an existing database: it drops and recreates sample objects.

```powershell
sqllocaldb start MSSQLLocalDB
$sample = Join-Path $env:TEMP 'mcp-instnwnd.sql'
Invoke-WebRequest 'https://raw.githubusercontent.com/microsoft/sql-server-samples/master/samples/databases/northwind-pubs/instnwnd.sql' -OutFile $sample
sqlcmd -S '(localdb)\MSSQLLocalDB' -E -b -Q "IF DB_ID(N'Northwind') IS NOT NULL THROW 50000, 'Northwind already exists; stop and review it.', 1; ELSE CREATE DATABASE [Northwind];"
# Continue only if database creation succeeded.
if ($LASTEXITCODE -eq 0) { sqlcmd -S '(localdb)\MSSQLLocalDB' -E -b -d Northwind -i $sample }
Remove-Item -LiteralPath $sample
```

Once Northwind is populated, configure the restricted database user:

```powershell
sqlcmd -S '(localdb)\MSSQLLocalDB' -E -b -i .\McpServer\Sql\ConfigureNorthwindReader.sql
dotnet run --project .\OllamaChat
```

If using the demo Ollama model, refresh its updated tool-chaining template once
with `ollama create mcp-learning-llama3.2 -f .\Modelfile`, then restart the chat.
This step is not needed for an OpenAI-compatible provider.

The setup deliberately fails if `McpNorthwindReader` already exists; do not grant
that user extra permissions or add it to database roles. Each tool connection
impersonates this loginless user with `NO REVERT`, disables pooling, and can only
read the `dbo` schema in Northwind. The owner connection is used only to establish
the restricted execution context, never to execute the model's query.

`list_database_tables` returns columns, types, nullability and primary keys.
`query_database` parses SQL and accepts exactly one SELECT (including CTEs),
rejecting writes, SELECT INTO, variable assignment and stacked statements.
Queries have a 15-second command timeout, return 20 rows by default (maximum 100),
and allow at most 32 columns. Text values are capped at 500 characters, binary/XML
values are omitted, and row data is limited to 32,000 serialized characters.
The JSON response reports `columns`, positional `rows`, `rowCount`, `truncated`
and `valuesTruncated`; a truncated result is not the complete answer.

Try: "List the Northwind tables", "How many customers are in Northwind?", or
"Show the five most expensive Northwind products". Schema discovery followed by
a query needs two model tool rounds; model tool selection is not guaranteed.

Database input-validation checks run in the normal self-test without SQL Server.
To also verify live schema discovery, sample counts, joins, limits and denied
operations (no LLM or web requests), run:

```powershell
$env:MCP_TEST_NORTHWIND = '1'
dotnet run --project .\OllamaChat -- --self-test
Remove-Item Env:\MCP_TEST_NORTHWIND
```

## What actually happens?

```text
You type a prompt
     |
     v
OllamaChat (host)
     |-- MCP client -- stdio / JSON-RPC --> McpServer
     |             initialize + tools/list <-- tool descriptions and schemas
     |
     |-- HTTP /api/chat or /v1/chat/completions --> LLM
     |   Sends conversation + discovered tool schemas
     |<-- Either an ordinary answer OR structured tool_calls
     |
     |   If the model requests a tool:
     |-- MCP client -- tools/call --> McpServer executes C# method
     |<-- Tool result
     |-- HTTP chat request --> LLM (conversation now includes tool result)
     |<-- Final answer
     v
Answer displayed
```

**Important:** The LLM does not directly connect to MCP or execute C#.
It proposes a structured tool call with a name and arguments. The **host**
validates the tool name, executes the request through its **MCP client**, then
gives the result back to the LLM. Here, the host automatically permits all five
demo tools, including sending search phrases to Bing and reading Northwind without further approval.
Database results are sent to the selected LLM provider and printed in local logs;
use only sample data, not confidential databases.
A real host should apply appropriate permissions and ask for
approval for sensitive or destructive tools.

MCP standardizes discovery and invocation between client and server. The LLM
HTTP API is a separate connection, not the MCP transport. This demo translates
MCP tool schemas and results into the selected provider's format in plain C#.
MCP also supports resources and reusable prompt templates; we intentionally
focus on tools. Your chat prompt is not an MCP prompt template.

## Read the code in this order

1. [McpServer/DemoTools.cs](McpServer/DemoTools.cs): descriptions, parameter schemas,
   and the actual tool methods. The opening hours are explicitly fictional.
2. [McpServer/Program.cs](McpServer/Program.cs): register tools and stdio transport.
   Server logs use **stderr** because stdout is reserved for MCP messages.
3. [OllamaChat/Program.cs](OllamaChat/Program.cs): launch the server, discover tools,
   and accept prompts.
4. [OllamaChat/OllamaConversation.cs](OllamaChat/OllamaConversation.cs): send schemas
   to the configured provider, inspect `tool_calls`, invoke MCP, append results, and ask again.
   The loop is limited to six model requests to prevent endless calls.
5. [OllamaChat/SelfTest.cs](OllamaChat/SelfTest.cs): exercise the actual MCP connection
   independently of the model.

The client locates the server's build output relative to its own build output,
using the same Debug/Release configuration. Keep the solution's folder layout;
this is a learning project, not a standalone published application.

## LLMChat.Api configuration

`LLMChat.Api` is a separate web API and does not use OllamaChat's settings.
Copy `LLMChat.Api\appsettings.example.json` to `LLMChat.Api\appsettings.json`
and supply the environment-specific values. In Visual Studio, select
`home (Ollama)` for local chat or `work (gpt-oss-120b)` for the Cloud Solutions
chat model. These profiles load `appsettings.home.json` or `appsettings.work.json`
over `appsettings.json`, respectively. Work uses the hosted OpenAI-compatible
provider and `bge-m3` for embeddings. The cloud API key must be
provided in the ignored base settings file or an environment variable; do not
put credentials in the tracked environment settings files. The `Development`
settings do not apply to either profile. The other launch profiles use
`Development` instead. Environment variables and command-line options can
override the settings files.

- `ChatProvider` and `EmbeddingProvider`: independently select `OpenAI` (the default) or `Ollama`.
- `ApiKey` and `Endpoint`: the OpenAI-compatible provider's key and base URL, required when either provider is `OpenAI`.
- `OllamaEndpoint`: Ollama's OpenAI-compatible base URL, normally `http://localhost:11434/v1/` (include the trailing slash).
- `ModelName` and `EmbeddingModelName`: model names available on their respective providers. Knowledge indexing and search require **1024-dimensional** embeddings.
- `LocalChatModelName`: Ollama model for `POST /llm/local`; when omitted, it uses `ModelName` only if `ChatProvider` is `Ollama`.
- `ConnectionStrings:Postgres`: an Npgsql connection string for your PostgreSQL database, for example `Host=localhost;Port=5432;Database=your_database;Username=your_user;Password=your_password`. The database must have the pgvector extension installed and enabled.
- `ModelTimeouts:ChatSeconds` and `ModelTimeouts:HealthSeconds`: request deadlines, defaulting to 75 and 30 seconds; slower local models may need longer. The 75-second embedding and knowledge-search deadlines remain separate.
- `SystemPrompt` and `KnowledgeSearch:MinimumSimilarity`: optional defaults; similarity must be between -1 and 1.
- `KnowledgeSearch:UseDocumentIndex`: selects the document index when true, or the Cyclus article index when false. The checked-in `appsettings.Development.json` overrides this to true in Development, including the Visual Studio launch profiles.

For local chat and embeddings, use `ChatProvider` and `EmbeddingProvider` set to
`Ollama`, `ModelName` set to `qwen2.5:7b`, and `EmbeddingModelName` set to
`mxbai-embed-large`. Install those models with `ollama pull qwen2.5:7b` and
`ollama pull mxbai-embed-large`, and run Ollama. `nomic-embed-text` produces
768 dimensions and is incompatible with the current 1024-dimensional knowledge
index. You can change `ModelName` to another installed chat model, such as
`gpt-oss:20b`; larger models may be slow and require longer timeouts. Local
Ollama does not require the cloud `ApiKey`, but PostgreSQL and an index are
still needed for knowledge-based chat. For example, set `ModelTimeouts` to
`{ "ChatSeconds": 600, "HealthSeconds": 600 }` for a slow local model.

`POST /llm/local` accepts JSON such as `{"message":"Explain what an API is."}`
and returns `{"response":"..."}` from Ollama. It is a single-turn general prompt,
independent of `/chat`, with no knowledge search, database access, or tools. It
uses `ModelTimeouts:ChatSeconds`. If `ChatProvider` is not `Ollama`, configure
`LocalChatModelName` to an installed Ollama model; without one, the endpoint
returns 503. Requests are sent to `OllamaEndpoint`, which must be trusted. The
endpoint has no authentication or medical safeguards; restrict access and do not
submit sensitive information or use it for medical decisions.

The example leaves the API key, embedding model, and connection string null
because their correct values depend on your provider and database. Do not commit
credentials: `appsettings.json` is Git-ignored. Environment variables such as
`ApiKey`, `EmbeddingModelName`, and `ConnectionStrings__Postgres` can override
the file; configure them in the process environment or your deployment's secret
store. Restart the app after changing settings. Provider requests send data to
the configured endpoint.

Knowledge search requires an index created with the configured embedding model.
For the article index, set `KnowledgeSearch:UseDocumentIndex` to false in the
active environment and run `dotnet run --project .\LLMChat.Api -- --index-knowledge`.
For the document index, apply `LLMChat.Api\Database\001_knowledge_documents.sql`
after enabling pgvector, then run `dotnet run --project .\LLMChat.Api -- --index-documents <reviewed-manifest.csv>`
with a reviewed manifest and its source files. Re-index after changing the embedding model.
`GET /health` checks API liveness only; it does not verify the provider or database.

## Experimental claim prediction

This experiment uses the SQL query in `LLMChat.Api\ClaimPrediction\claim-baseline.sql`:
organization 1, facility 1, encounter type 1, default invoice date October 29, 2026,
with current final status 9 (fully approved) or 71 (fully rejected). Each training
query may select at most seven inclusive invoice dates. It reads
`ConnectionStrings:ZyklusCoreConnection`; use a read-only SQL Server account and
store credentials in a secret store or environment variable, not tracked settings.
The query uses `NOLOCK`, which can return inconsistent or uncommitted data.
Each `ClaimServices` item includes a `RejectionReasons` array resolving its
`ReasonCode` against `Rcm_ParameterType` with `ParameterGroup = 2`. Matching is
by exact code; unmapped or missing codes yield an empty array while the original
`ReasonCode` is retained. Reasons are outcome metadata only: the current learner
ignores them, and `/predict` does not return or predict rejection reasons.

The training data is the **final claim state**, not a submission-time snapshot.
Scores are uncalibrated and must not be used for clinical, coverage, or billing
decisions. Random cross-validation is not a test of future performance. An
independent later-submission evaluation and submission-time snapshots are needed
before considering operational use. The API does not provide an LLM reviewer.

Enable the new experimental endpoints only for local testing, for example:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'work'
$env:ClaimPrediction__ExperimentalEnabled = 'true'
dotnet run --project .\LLMChat.Api --no-launch-profile --urls http://localhost:5088
```

The experimental endpoints accept loopback requests only, but have no user
authentication; do not expose them through a reverse proxy or shared host.
The existing `/claim-prediction/baseline` endpoint is not covered by this opt-in
or loopback check and also has no authentication; restrict access to the API.

### Protected extraction batches and temporal evaluation

Use `POST /claim-prediction/experiment/batches` with, for example,
`{"invoiceDateFrom":"2026-10-25","invoiceDateTo":"2026-10-29"}`. Each call
runs one query covering at most seven inclusive days. Save the returned `batchId`;
repeat with non-overlapping date ranges. Do not query the live database without
considering its load. The query remains the same final-state query and uses
`NOLOCK`. Batch files are immutable and contain claim IDs, timestamps, labels and
structured features (not names, notes, or preauthorization numbers). They are
sensitive, not anonymous. ASP.NET Core Data Protection encrypts and authenticates
them under `%LOCALAPPDATA%\McpLearning\ClaimPrediction\Datasets` by default;
`ClaimPrediction:DatasetDirectory` overrides the location. Restrict filesystem
access to the batches **and the Data Protection key ring**. Key storage and
at-rest protection depend on the host: configure persistent, access-controlled,
protected key storage and backups for the deployment. Losing or changing keys,
application identity or account may make batches unreadable.

Use `POST /claim-prediction/experiment/evaluate-batches` with JSON such as
`{"trainingBatchIds":["<earlier-batch-guid>"],"holdoutBatchIds":["<later-batch-guid>"],"cutoff":"2026-11-13T00:00:00"}`.
Use database-local time without an offset. Each batch must have a unique ID,
non-overlapping invoice dates and the same query fingerprint. The evaluation
requires both outcomes and at least 30 eligible claims in each group. Training
claims must be submitted and have responses before the cutoff; holdout claims
must be submitted on or after it. Other rows are counted as excluded. This runs
both ML.NET models on the same holdout and returns aggregate metrics, but does
not save a model or change `/predict`. Repeatedly examining the same holdout or
tuning based on it means it is no longer an untouched final test. An invoice-date
batch alone does not guarantee submission-time order, and the assumed response
and final-state limitations remain. No automatic multi-batch extraction occurs.

In Postman, send `POST http://localhost:5088/claim-prediction/experiment/train`
with JSON `{"allowRandomValidation":true,"invoiceDateFrom":"2026-10-25","invoiceDateTo":"2026-10-29"}`.
Dates may be omitted together to use October 29. This evaluates five deterministic
claim-ID folds and then trains the saved model on all valid rows. Four rows in
the checked sample had response timestamps before submission and were excluded.
The endpoint compares ML.NET SDCA logistic regression and FastTree on identical
splits; `"algorithm":"logistic"` (default) or `"algorithm":"fastTree"` selects
which model to save. Both use hashed categorical/code features (hash collisions
are possible) and ML.NET normalization. Results include precision, recall, AUC,
Brier score, score-bin calibration evidence, a majority-class baseline, and payer
breakdowns only for groups with at least 30 evaluation claims. The bins and
payer groups may still be too small for reliable conclusions. For an exploratory time holdout instead,
provide `{"cutoff":"2026-11-12T00:00:00","invoiceDateFrom":"2026-10-25","invoiceDateTo":"2026-10-29"}`
using the database's local time; training responses must precede the cutoff. The extract may be too small
to produce a valid holdout, in which case training fails explicitly. Even this
holdout assumes `ResponseReceivedOn` reflects the final label, which is not yet
verified, and cannot fix the final-state leakage risk.

Then send `POST http://localhost:5088/claim-prediction/experiment/predict` with
JSON using the same category IDs and exact diagnosis and service codes as the
SQL data. For example (synthetic values):

```json
{
  "payerId": 121, "policyId": 60842, "clinicId": 4599, "doctorId": 77473,
  "specialtyId": null, "claimType": 1, "gender": 2, "visitType": 1,
  "age": 30, "gross": 150, "net": 150, "hasPreAuthorization": false,
  "diagnosisCodes": ["R50.9"], "serviceCodes": ["010020083"]
}
```

The response contains the model version, a rejection score, input warnings for
missing or unseen features, and a limitation warning; the score is **not a
calibrated probability**. ML.NET saves the normalization/trainer pipeline as a
versioned `.zip`, with feature-vocabulary and evaluation metadata in a `.json` file,
under `%LOCALAPPDATA%\McpLearning\ClaimPrediction` by default;
`ClaimPrediction:ModelDirectory` can override it. These files can reveal features
and training patterns; restrict access. `latest.txt` points to the selected model.
The earlier handwritten-model format is incompatible: retrain to create an ML.NET
model. No patient names or clinical text are used as model inputs.

## Outpatient hospital database

Enable the PostgreSQL `vector` extension in your chosen database, then apply
`LLMChat.Api\Database\002_hospital_outpatient.sql` to create the `hospital` schema:

```powershell
psql -h localhost -p 5432 -U postgres -d postgres -v ON_ERROR_STOP=1 -f .\LLMChat.Api\Database\002_hospital_outpatient.sql
psql -h localhost -p 5432 -U postgres -d postgres -v ON_ERROR_STOP=1 -f .\LLMChat.Api\Database\002_hospital_outpatient_test.sql
```

The client prompts for the password; do not put credentials in scripts. The test
script uses synthetic data and rolls back its inserts (identity sequences may
advance). The clinical tables use `IF NOT EXISTS`, but the vector table and index
in the creation script do not; do not rerun it after they exist. Neither script
migrates existing tables with different definitions.

- `patients`: medical record number, name, birth date, sex, and contact details.
- `doctors`: license number, specialty, contact details, and active status.
- `encounters`: patient, attending doctor, visit status, timestamps, and notes.
- `encounter_complaints`: multiple complaints, one optional chief complaint,
  onset, duration description, and optional severity score (0-10).
- `encounter_diagnoses`: diagnosing doctor, description, optional paired code
  system/code, provisional/confirmed/ruled-out status, and one optional primary
  diagnosis that has not been ruled out. Code values are not terminology-validated.
- `prescriptions` and `prescription_items`: prescribing doctor and multiple
  medications with strength, dose, route, frequency, duration, quantity, and instructions.
- `encounter_vital_signs`: repeated timestamped observations; temperature in
  Celsius, blood pressure in mmHg, heart rate in bpm, breaths per minute,
  oxygen saturation percentage, weight in kg, height in cm, and pain score (0-10).
  At least one measurement is required; blood pressure requires both components.

Foreign keys prevent orphaned records and deletion of referenced clinical data.
Checks validate data shape, not clinical appropriateness or prescribing safety.
This is a learning schema, not a production EHR: authentication, authorization,
audit history, privacy controls, terminology validation, and clinical workflows
are not implemented. Neither doctor nor LLM endpoint reads these tables yet.
Use synthetic data only until those controls are implemented.

After creating the tables, load synthetic development data with:

```powershell
psql -h localhost -p 5432 -U postgres -d postgres -v ON_ERROR_STOP=1 -f .\LLMChat.Api\Database\003_hospital_outpatient_seed.sql
```

This inserts 1,000 fictional adult patients, 50 doctors, and 5,000 encounters
(3,500 completed, 500 in progress, 500 scheduled, and 500 cancelled). Each
completed/in-progress encounter follows one of 16 common adult outpatient
scenarios, such as hypertension, type 2 diabetes, cystitis, pneumonia, or cellulitis.
Its chief and secondary complaints, two vital-sign readings, Family Medicine or
Internal Medicine doctor, ICD-10-CM primary diagnosis, ruled-out differential,
and one prescription match that scenario and the patient's age/sex eligibility.
Prescriptions use real common medications with standard adult outpatient doses;
pneumonia and allergic rhinitis include two items. The seed creates 8,000 complaints,
diagnoses, and vital-sign readings, plus 4,000 prescriptions. The prescription item
count varies with scenario selection (4,498 during validation on 2026-11-28).

The seed does not model allergies, pregnancy, kidney or liver function, drug
interactions, comorbidities, or detailed clinical decision rules. Use it only to
test data access and workflows, not prescribing or medical decision-making. Names
are fictional, contacts use `example.invalid`, and phone numbers are omitted.

The seed commits all inserts atomically and verifies counts, specialty and
patient eligibility, and expected diagnosis codes before committing. It uses
generated IDs safely even when other records exist and never deletes or
updates existing data. A repeat run aborts with an explicit error if any `HOSP-DEMO-`
patient/doctor/encounter identifiers exist. Use a fresh development database for a
new seed; do not run against production. Validation of the script during development
is rolled back, so running the command above is necessary to persist the demo data.

### Encounter knowledge source

After creating the hospital tables and enabling pgvector, run
`LLMChat.Api\Database\004_hospital_encounter_knowledge.sql`. It creates the
vector table and index if absent, and creates or replaces the source view. It can
be run if you already created the vector table manually; it does not migrate an
existing table or index with an incompatible definition. To inspect the view:

```sql
SELECT count(*) FROM hospital.encounter_knowledge_source;
SELECT encounter_id, retrieval_text, case_data
FROM hospital.encounter_knowledge_source ORDER BY encounter_id LIMIT 3;
```

The view has one row per completed encounter (3,500 for the demo seed); it does
not generate or insert embeddings. Age, sex, complaints and measurements are used
for retrieval; diagnoses (with status) and issued prescriptions are stored in the
case data. Patient names and contact fields are excluded, but free-text complaints
and instructions may still contain identifiers or sensitive data. This is not a
de-identification process. Restrict access and review content before using real
records or sending data to an embedding or language model. These cases are examples,
not validated clinical guidance; do not use them to make or automate medical decisions.

To index the synthetic completed encounters, start Ollama with `mxbai-embed-large`
installed and run from the repository root:

```powershell
dotnet run --project .\LLMChat.Api --launch-profile "home (Ollama)" -- --index-hospital
```

In Visual Studio, open **View > Terminal**, make sure the current directory is
the repository root, and run the same command. It builds and runs `LLMChat.Api`
with the `home (Ollama)` profile. The `--` separates `dotnet run` options from
application arguments; `--index-hospital` runs the indexer instead of starting
the web server. PostgreSQL and Ollama must both be running.

To debug with breakpoints, add a separate `Project` launch profile in
`LLMChat.Api\Properties\launchSettings.json` with `commandLineArgs` set to
`--index-hospital` and `ASPNETCORE_ENVIRONMENT` set to `home`. Select that
profile in Visual Studio, set a breakpoint in `HospitalEncounterIndexer.cs`,
and press **F5**. The indexing operation writes to the configured database;
use synthetic development data only.

This sends each changed encounter's retrieval text to the configured embedding
provider and stores its vector and case data in `hospital.encounter_knowledge`.
It skips rows whose content and embedding model have not changed. The run is a
single transaction; failure or Ctrl+C rolls back its changes. It may take time
for 3,500 encounters. Concurrent index runs are rejected. Rows for encounters no
longer completed are not deleted; a future retrieval implementation must exclude
stale or changed rows. Source data can change during or after indexing, so rerun
after changes and don't treat the stored copy as automatically synchronized.
Indexing alone does not make the LLM use these rows.

```sql
SELECT count(*) FROM hospital.encounter_knowledge;
```

To smoke-test similarity search, run `LLMChat.Api\Database\005_test_hospital_similarity.sql`
in pgAdmin. It uses the first current indexed encounter as a query and displays up
to five other current encounters indexed with the same model, their presentations,
diagnoses, and cosine similarity. An empty result means there is no eligible query
or matching record; confirm indexing has completed and the source has not changed.
This tests search using an existing vector, not a new patient prompt or LLM answer.
Similarity is not diagnostic confidence, and these synthetic cases are not clinical
recommendations. Results may contain sensitive information if real data is used.

### Search synthetic encounters from the API

The route is disabled by default. For local development only, add the following
property to the existing top-level JSON object in the ignored
`LLMChat.Api\appsettings.json` (keep the other settings and separate properties
with commas), then restart using `home (Ollama)`:

```json
"HospitalSearch": { "Enabled": true }
```

`POST /hospital/encounters/search` accepts a JSON `presentation` string. It sends
that text to the configured embedding provider and returns up to five current
same-model encounters with similarity scores. There is no relevance threshold: a
returned case may be irrelevant. A 503 indicates no current indexed rows for the
configured model or an unavailable database; rerun the hospital indexer if necessary.
The endpoint does not call the LLM.

This endpoint has no authentication and returns stored case details, including
prescriptions. Enable it only on a trusted local development host containing synthetic
records. It is not suitable for real patient data or medical decisions. Do not send
identifiers or sensitive information to the embedding provider. Source changes can
make matches stale; the search excludes rows whose stored content differs from the
current completed encounter view, but is not a clinical safety or privacy check.

### Conversational fictional encounter demo

For a local synthetic-data demonstration, add `"HospitalDemo": { "Enabled": true }`
to the ignored `LLMChat.Api\appsettings.json` and restart the API with the
`home (Ollama)` profile. This is independently disabled by default; enabling it
does not require enabling `HospitalSearch`. POST a JSON `presentation` to
`/hospital/demo/summarize` (see `ConsoleApp2.Api.http`). The embedding provider
receives that input; the local Ollama chat model receives the input and presentations
and recorded diagnoses of up to five current `HOSP-DEMO-E-` encounters. It is
prompted to respond conversationally, ask follow-up questions, discuss tests a
clinician might consider, and distinguish examples from the presentation. To
continue, send the latest user message as `presentation` and include previous
turns in `history` as objects with `role` (`user` or `assistant`) and `content`.
The server does not store history or send anything to a clinician. It accepts at
most 20 history turns and 24,000 characters in total. Retrieval uses the current
and previous user messages, not assistant responses. Prescriptions are not passed
to the chat model. The response retains the `summary`
field, warning, and retrieved encounter IDs and similarity scores. Scores are not
confidence, returned cases may be irrelevant, and model-generated claims are not
validated. Prefix filtering is not proof of de-identification or data provenance.

The endpoint has no authentication. Enable only on a trusted local development host
with synthetic records, and never enter real patient information. This is not a doctor,
diagnosis or prescribing service. Prompt instructions are not a reliable medical
safety control; do not use its output for clinical decisions. Changes to source records
require reindexing. LLM and embedding providers must be configured and available.

## Verify

```powershell
dotnet run --project .\OllamaChat -- --self-test
dotnet run --project .\OllamaChat -- --prompt 'What is 17 plus 25?'
dotnet run --project .\OllamaChat -- --prompt 'When does Learning Bookshop open on Saturday?'
dotnet run --project .\OllamaChat -- --prompt 'Search the web for Kubernetes and tell me what it is.'
dotnet run --project .\OllamaChat -- --prompt 'Say hello in one sentence.'
```

The self-test requires no LLM service. It checks provider requests with mocked
HTTP responses, discovery, argument schemas, real MCP tool calls,
negative/decimal addition, store data, and invalid argument errors.
It does not contact Bing; the search prompt above is a separate live check.
The search uses a hidden browser and returns search result snippets, not full
web pages. Bing may block automated searches, require consent or a CAPTCHA,
or change its results page; these cases produce a tool error. Search results are
untrusted external content and may be inaccurate or incomplete. If a search
fails, the chat reports the error and clears the current conversation instead
of presenting an answer as though the search succeeded.
For live checks, look for `Tool requested`, `tools/call`, the tool result,
and the final answer. The greeting should have no `tools/call` line.
Logs show prompts' tool arguments and results locally, so avoid sensitive input.

## Experiment

Add another public static method to `DemoTools`, annotate it with
`[McpServerTool(Name = "...")]` and `[Description("...")]`, then rebuild and
restart the client. It is discovered automatically; no tool-routing switch
needs updating. Keep new tools read-only while learning.

## Official references

- [MCP introduction](https://modelcontextprotocol.io/docs/getting-started/intro)
- [Official MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk)
- [Ollama tool calling](https://docs.ollama.com/capabilities/tool-calling)
