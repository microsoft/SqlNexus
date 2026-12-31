# SQL Nexus MCP Server

A Model Context Protocol (MCP) server for AI-assisted analysis of SQL Nexus diagnostic databases.

**Built**: `.NET Framework 4.8` | **Executable**: `bin\Release\SqlNexus.McpServer.exe`

---

## What It Does

Enables **AI-assisted SQL Server performance diagnostics** through natural language queries with GitHub Copilot. Ask questions like:

- *"Is there high CPU on this system?"*
- *"Which queries are causing it?"*
- *"Is I/O slow and is SQL Server the contributing factor?"*

And get **instant, data-driven answers** from your PSSDiag/SQLLogScout diagnostic collections.

> **Note**: Use **VS Code Copilot Chat** (`Ctrl+Shift+I`) or **GitHub Copilot CLI** (`copilot`) to interact with the MCP server — not GitHub Copilot Workspace.

---

## Prerequisites

- .NET Framework 4.8 (installed with SQL Nexus)
- SQL Nexus database with imported PSSDiag/SQLLogScout data
- GitHub Copilot extension in VS Code

---

## Setup

> Quick start (recommended): run `CopilotIntegration/Register-SqlNexusCopilotIntegration.ps1` from the repository root. It registers MCP + agent automatically. Elevated SQL identities are blocked by default; see **Least-privilege SQL execution** below when the engineer is a SQL administrator.

### 1. Build

```powershell
cd SqlNexus.McpServer
dotnet restore
dotnet build -c Release
```

Output: `bin\Release\SqlNexus.McpServer.exe`

### 2. Configure MCP

There are two ways to register the MCP server with VS Code and Copilot CLI:

- **Option A (recommended):** run the registration script, which writes the configuration for you.
- **Option B:** edit `mcp.json` / `mcp-config.json` manually.

#### Option A: Registration script (recommended)

`CopilotIntegration\Register-SqlNexusCopilotIntegration.ps1` registers the `sqlnexus_mcp` server for both VS Code (`%APPDATA%\Code\User\mcp.json`) and Copilot CLI (`%USERPROFILE%\.copilot\mcp-config.json`). Unless you pass `-McpOnly`, it also installs the SQL Nexus Diagnostic Agent. It configures Windows Integrated Authentication by default. For SQL Authentication use `-AuthMode Sql -UserId <login>`: the script prompts for the password and stores it in a DPAPI-protected file for the current Windows user; it is never written to a configuration file or command line (see **Optional SQL Authentication** below).

Run it from the root of the SQL Nexus folder (the parent of `CopilotIntegration`). `-EncryptionMode` and `-CertificateValidation` are **required**, so the TLS policy is always an explicit choice:

```powershell
.\CopilotIntegration\Register-SqlNexusCopilotIntegration.ps1 `
    -Server "localhost" `
    -Database "SqlNexus" `
    -EncryptionMode Mandatory `
    -CertificateValidation Validate
```

Script parameters:

| Parameter | Description | Default |
|-----------|-------------|---------|
| `-Server` | SQL Server instance name (`--server`) | `localhost` |
| `-Database` | SQL Nexus database name (`--database`) | `SqlNexus` |
| `-Database2` | Second SQL Nexus database used by the `compare_nexus_databases` tool (`--database2`) | *(none)* |
| `-EncryptionMode` | **Required.** `Optional`, `Mandatory` or `Strict` (`--encrypt`). `Mandatory` works with SQL Server **Force Encryption**; `Strict` (TDS 8.0) is required for **Force Strict Encryption**; `Optional` does not require encryption from the client | *(required)* |
| `-CertificateValidation` | **Required.** `Validate` checks the SQL Server certificate. `TrustServerCertificate` skips validation (lab use only) and writes both `--trust-server-certificate true` and `--allow-certificate-validation-bypass true` | *(required)* |
| `-ElevatedPrincipalPolicy` | `Block` rejects elevated SQL identities; `ImpersonateReader` accepts the connection only after entering the non-revertible loginless reader context (see **Least-privilege SQL execution** below) | `Block` |
| `-McpOnly` | Register only the MCP server; do not install or change the custom agent | *(off)* |
| `-Force` | Replace an existing `sqlnexus_mcp` entry or agent that has different content. Not needed for a first registration | *(off)* |
| `-McpExecutablePath` | Full path to `SqlNexus.McpServer.exe`. Use it when running from a source build (`bin\Release\...`) instead of a release package | `<InstallRoot>\SqlNexus.McpServer\SqlNexus.McpServer.exe` |
| `-InstallRoot` | Root of the SQL Nexus installation (used to find the executable, agent and skills) | Parent of the script folder |
| `-CopilotHome` | Copilot CLI home folder | `%USERPROFILE%\.copilot` |
| `-VsCodeUserData` | VS Code user data folder containing `mcp.json` | `%APPDATA%\Code\User` |

Registration scenarios (all examples use the local default instance `.`; replace `-Server` and `-Database` with your own values):

**1. SQL Server with a trusted certificate and server-side encryption**

Encryption is required and the server certificate is validated. This is the recommended configuration for production systems.

```powershell
.\CopilotIntegration\Register-SqlNexusCopilotIntegration.ps1 `
    -Server "." `
    -Database sqlnexus `
    -EncryptionMode Mandatory `
    -CertificateValidation Validate `
    -ElevatedPrincipalPolicy "ImpersonateReader" `
    -Force
```

**2. Lab server with an untrusted or self-signed certificate (`TrustServerCertificate`)**

Encryption is required but the certificate is not validated, so an on-path attacker could impersonate the SQL Server. Registration prints a warning. Use it only in a lab environment you control.

```powershell
.\CopilotIntegration\Register-SqlNexusCopilotIntegration.ps1 `
    -Server "." `
    -Database sqlnexus `
    -EncryptionMode Mandatory `
    -CertificateValidation TrustServerCertificate `
    -ElevatedPrincipalPolicy "ImpersonateReader" `
    -Force
```

**3. Optional encryption (not recommended for production systems)**

The client does not require encryption. The connection is still encrypted if SQL Server requires it, but otherwise queries, results and credentials can be observed on the network. Registration prints a warning.

```powershell
.\CopilotIntegration\Register-SqlNexusCopilotIntegration.ps1 `
    -Server "." `
    -Database sqlnexus `
    -EncryptionMode Optional `
    -CertificateValidation Validate `
    -ElevatedPrincipalPolicy "ImpersonateReader" `
    -Force
```

> `-ElevatedPrincipalPolicy "ImpersonateReader"` is used above for engineers whose Windows identity is a SQL administrator; omit it to keep the default `Block`. `-Force` is only needed when replacing an existing registration.

Two combinations are rejected and nothing is written: `-EncryptionMode Strict` with `-CertificateValidation TrustServerCertificate` (Strict always requires certificate validation, so use `-CertificateValidation Validate`), and `-EncryptionMode Optional` with `-CertificateValidation TrustServerCertificate` (use `Mandatory` for an encrypted connection to a lab certificate). For the full behavior matrix, see **TLS certificate validation** below.

#### Option B: Manual registration in `mcp.json`

If you prefer not to use the script, edit the configuration files yourself.

##### VS Code

Press `Ctrl+Shift+P` → Type: **"MCP: Open User Configuration"**

Add this to `mcp.json`:

> **Note**: Replace `C:\path\to\SqlNexus.McpServer` in the examples below with the actual path where your SQL Nexus repository is located.

```json
{
  "mcpServers": {
    "sqlnexus_MCP": {
      "command": "C:\\path\\to\\SqlNexus.McpServer\\bin\\Release\\SqlNexus.McpServer.exe",
      "args": ["--server", "localhost", "--database", "SqlNexus", "--trusted-connection", "true", "--elevated-principal-policy", "block"]
    }
  }
}
```

> Change `localhost` and `SqlNexus` in `args` to match your SQL Server instance and database name. If omitted, both default to `localhost` and `SqlNexus`.

##### Copilot CLI

**1. Start Copilot CLI in interactive mode:**
```bash
copilot
```

**2. Type `/mcp` and press Enter.**

Copilot CLI will list all registered MCP servers and show a line at the bottom pointing to the configuration file like:
```
Config: C:\path\to\.copilot\mcp-config.json
```

**3. Open that config file in VS Code or any text editor:**
```bash
code "C:\path\to\.copilot\mcp-config.json"
```

**4. Add the following entry** — note the Copilot CLI config uses `"type": "stdio"` (VS Code does not):
```json
{
  "mcpServers": {
    "sqlnexus_MCP": {
      "type": "stdio",
      "command": "C:\\path\\to\\SqlNexus.McpServer\\bin\\Release\\SqlNexus.McpServer.exe",
      "args": ["--server", "localhost", "--database", "SqlNexus", "--trusted-connection", "true", "--elevated-principal-policy", "block"]
    }
  }
}
```

**5. Save the file**

### 3. Update Connection Details (manual registration)

All non-sensitive settings go in `args`. Passwords are never placed in `args`, `appsettings.json` or `env`; SQL Authentication passwords are stored with `--set-credential` (see **Optional SQL Authentication** below):

| Argument | Description | Default |
|----------|-------------|--------|
| `--server` | SQL Server instance name | `localhost` |
| `--database` | SQL Nexus database name | `SqlNexus` |
| `--database2` | Second SQL Nexus database used by the `compare_nexus_databases` tool (aliases: `--database-for-comparison`, `--database_for_comparison`) | *(none)* |
| `--trusted-connection` | `true` = Windows Auth, `false` = SQL Auth (requires `--user-id` and a stored credential) | `true` |
| `--user-id` (`SqlNexus:UserId`) | SQL login name; only used with `--trusted-connection false` | *(none)* |
| `--elevated-principal-policy` | `block` rejects elevated SQL identities; `impersonate-reader` accepts the connection only after entering the non-revertible loginless reader context | `block` |
| `--encrypt` (`SqlNexus:Encrypt`) | `Optional`, `Mandatory` or `Strict`. `Optional` does not require encryption from the client (the connection is still encrypted if SQL Server requires it) and logs a startup warning. `Mandatory` works with SQL Server **Force Encryption**. `Strict` uses TDS 8.0 and is required when SQL Server uses **Force Strict Encryption**. For compatibility, `true` maps to `Mandatory` and `false` to `Optional` | `Mandatory` |
| `--trust-server-certificate` (`SqlNexus:TrustServerCertificate`) | `true` skips SQL Server certificate validation. Refused unless `--allow-certificate-validation-bypass true` is also set, and rejected with `--encrypt Strict` or `--encrypt Optional` | `false` |
| `--allow-certificate-validation-bypass` (`SqlNexus:AllowCertificateValidationBypass`) | Explicit opt-in required before `TrustServerCertificate` can be honored. Intended for lab/self-signed certificates only; a warning is logged at every startup | `false` |

`Test-McpServer.ps1` accepts these TLS arguments when reading a registered configuration, including
registrations generated by `-ForceRegistration`. It preserves the arguments passed to the MCP server
and rejects invalid TLS values or certificate-bypass combinations before launching it. Registrations
without TLS arguments remain supported with the server's secure defaults.

### TLS certificate validation

The MCP server encrypts the SQL connection (`Encrypt=Mandatory`) and validates the server certificate chain and name by default, matching the desktop application. Query results flow into an LLM's context, so an on-path attacker who can impersonate the SQL Server could tamper with that data (and capture SQL-auth credentials). This matters when SQL Server is reached across a network; `localhost`/LocalDB connections are not network-exposed.

| Encryption mode | Certificate validation | Behavior |
|-----------------|------------------------|----------|
| `Optional` | Validate | Client does not require encryption; the connection is encrypted only if SQL Server requires it |
| `Optional` | TrustServerCertificate | Rejected |
| `Mandatory` | Validate | Encryption required and certificate validated |
| `Mandatory` | TrustServerCertificate | Encryption required, certificate identity not validated (lab only) |
| `Strict` | Validate | TDS 8.0 Strict encryption with certificate validation |
| `Strict` | TrustServerCertificate | Rejected: Strict always requires certificate validation |

If the server uses a self-signed certificate (for example a lab instance), prefer installing that certificate as trusted. Otherwise, knowingly opt in by adding all three arguments to the registration (`Register-SqlNexusCopilotIntegration.ps1 -EncryptionMode Mandatory -CertificateValidation TrustServerCertificate` generates them for you):

```json
"args": ["--server", "labserver", "--database", "SqlNexus", "--encrypt", "Mandatory",
         "--trust-server-certificate", "true", "--allow-certificate-validation-bypass", "true"]
```

With only `--trust-server-certificate true`, the server refuses to start.

### Least-privilege SQL execution

SQL Nexus imports now finish by creating a loginless database user named `SqlNexusMcpReader`, adding only that user to `db_datareader`, and setting the imported database to `READ_ONLY`. The user has no SQL login, password, or server-level permissions.

The MCP server checks the effective SQL identity and database state before accepting requests:

- `block` (default) refuses startup when the Windows identity is `sysadmin`, `db_owner`, has write/DDL permissions, or otherwise controls the database.
- `impersonate-reader` permits an elevated Windows identity only for connection establishment. Every SQL connection immediately executes `EXECUTE AS USER = 'SqlNexusMcpReader' WITH NO REVERT`, disables connection pooling, and verifies the restricted context before any tool request runs.
- Both the primary and optional comparison databases must be read-only and pass the same validation.

For a field engineer whose Windows identity is a SQL administrator, register explicitly with:

```powershell
.\CopilotIntegration\Register-SqlNexusCopilotIntegration.ps1 `
    -Server "localhost" `
    -Database "SqlNexus" `
    -EncryptionMode Mandatory `
    -CertificateValidation Validate `
    -ElevatedPrincipalPolicy ImpersonateReader
```

This option does not allow MCP queries to run elevated. Startup fails if `SqlNexusMcpReader` is missing, is not a loginless SQL user, belongs to any role other than `db_datareader`, has unexpected direct permissions, owns database securables, or cannot be impersonated. Existing databases created before this feature must be re-imported or hardened by an administrator before MCP access.

#### Hardening an existing SQL Nexus database

You can harden an existing, previously-created SQL Nexus database by creating the `SqlNexusMcpReader` user, adding it to `db_datareader`, and setting the database to read-only. Re-importing with the current SQL Nexus version is preferred. When preserving an older imported database is necessary, a SQL administrator can run the following once after replacing `SqlNexus` with the exact database name:

```sql
USE [master];
DECLARE @db sysname = N'SqlNexus';

IF DB_ID(@db) IS NULL OR DB_ID(@db) <= 4
    THROW 51000, 'A valid user database name is required.', 1;

DECLARE @quotedDb sysname = QUOTENAME(@db);
DECLARE @sql nvarchar(max) = N'USE ' + @quotedDb + N';
IF DATABASE_PRINCIPAL_ID(N''SqlNexusMcpReader'') IS NOT NULL
    THROW 51000, ''The reserved SqlNexusMcpReader principal already exists. Inspect and remove it before hardening this database.'', 1;
CREATE USER [SqlNexusMcpReader] WITHOUT LOGIN;
ALTER ROLE [db_datareader] ADD MEMBER [SqlNexusMcpReader];';

EXEC sys.sp_executesql @sql;
SET @sql = N'ALTER DATABASE ' + @quotedDb + N' SET READ_ONLY WITH ROLLBACK IMMEDIATE;';
EXEC sys.sp_executesql @sql;
```

Do not add `SqlNexusMcpReader` to any other role, grant it direct permissions, or make it the owner of database securables. The MCP startup check independently verifies the exact reader configuration before accepting requests. If the reserved principal already exists, inspect its role memberships, permissions, and ownership before removing it; do not drop an unknown principal without first transferring anything it legitimately owns.

**Optional SQL Authentication** — Windows Integrated Authentication with `SqlNexusMcpReader` impersonation is recommended and requires no stored password. If SQL Authentication is explicitly required, use a least-privilege login (not `sa`) and store its password once with the credential commands. The password is encrypted with Windows DPAPI (current user) in `%LOCALAPPDATA%\SqlNexus\McpCredentials`; the MCP entry holds only the user name:
```powershell
# Prompts for the password (masked, entered twice) and stores it for the current Windows user
.\SqlNexus.McpServer.exe --set-credential --server "localhost" --user-id "sqlnexus_reader"
.\SqlNexus.McpServer.exe --check-credential --server "localhost" --user-id "sqlnexus_reader"
.\SqlNexus.McpServer.exe --delete-credential --server "localhost" --user-id "sqlnexus_reader"
```
```json
{
  "mcpServers": {
    "sqlnexus_MCP": {
      "command": "C:\\path\\to\\SqlNexus.McpServer\\bin\\Release\\SqlNexus.McpServer.exe",
      "args": ["--server", "localhost", "--database", "SqlNexus", "--trusted-connection", "false", "--user-id", "sqlnexus_reader"]
    }
  }
}
```
Use the same `--server` text for `--set-credential` and the registered `args`; the credential is keyed by that exact text (case-insensitive). `--set-credential` also accepts `--password-stdin` (one line on redirected standard input) for scripted use; the registration script uses it so the password never appears on a command line. The credential works only for the same Windows user on the same machine, and does not protect against malware running as that user. A plaintext `SqlNexus:Password` in any JSON configuration file makes the server refuse to start. The `SqlNexus__Password` environment variable is still honored as a compatibility fallback (it logs a warning, because environment variables can be exposed through process inspection and dumps).

**Remote server example:**
```json
"args": ["--server", "SERVERNAME\\INSTANCE", "--database", "SqlNexus_Production", "--trusted-connection", "true"]
```

**Comparing two databases** (two captures, servers, or runs) — supply a second database with `--database2`:
```json
"args": ["--server", "localhost", "--database", "sqlnexus_setup1", "--database2", "sqlnexus_setup2", "--trusted-connection", "true"]
```
Then invoke the `compare_nexus_databases` tool to get a side-by-side comparison of server properties, database options, database scoped configurations, and (when ReadTrace is present in both) query performance.

### 4. Restart VS Code

Close and reopen VS Code completely to load the MCP server.

### 5. Ask Questions in Copilot Chat

Open Copilot Chat (`Ctrl+Shift+I`) and start diagnosing!

---

## Testing

### Run the Test Script

When working from the repository, run the authoritative source script:

```powershell
path\to\SqlNexus.McpServer\Test-McpServer.ps1
```

For a packaged SQL Nexus build, run the single staged copy at
`sqlnexus\bin\<Configuration>\SqlNexus.McpServer\Test-McpServer.ps1`. Files elsewhere under
`bin` are stale build artifacts and can be removed with a clean build.

The script checks prerequisites, tests the SQL connection, and lets you interactively invoke tools.

The validator drains stdout and stderr asynchronously before writing requests to stdin, preventing
redirected-pipe deadlocks with large request batches or startup diagnostics on Windows PowerShell 5.1.
If an older packaged validator hangs during all-tools validation, replace the staged script above
with the current source script.

Interactive connection setup also prompts for `Encryption mode (Optional/Mandatory/Strict)`
and `Certificate validation (Validate/TrustServerCertificate)`. Press Enter to keep `Mandatory`
and `Validate`. Supplying `-EncryptionMode` or `-CertificateValidation` skips its corresponding
prompt. Invalid choices are prompted again; certificate bypass is rejected unless encryption is
`Mandatory`. Warnings explain the risks of `Optional` and lab-only certificate bypass.

The selected TLS policy is used by individual tool tests, **Test All Tools Using Current Connection
Settings**, and registration from the menu. Interactive `-ForceRegistration` also prompts for TLS
settings that were not supplied. Automated runs never prompt and keep secure defaults unless
explicitly overridden. The preliminary basic SQL connectivity check does not validate the MCP TLS
policy; the actual MCP tool test does.

For a lab server with an untrusted certificate, select `Mandatory` and `TrustServerCertificate`,
or supply both options explicitly:

```powershell
.\Test-McpServer.ps1 -EncryptionMode Mandatory -CertificateValidation TrustServerCertificate
```

Prefer installing a trusted SQL Server certificate. `Optional` does not require encryption and
does not bypass certificate validation when SQL Server requires encryption.

### Manual MCP Protocol Test

```powershell
cd bin\Release
@(
  '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"test","version":"1.0"}}}',
  '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"analyze_wait_stats","arguments":{}}}'
) -join "`n" | .\SqlNexus.McpServer.exe --server localhost --database SqlNexus
```

---

## Diagnostic Tools

The server advertises the full catalog below. The authoritative list is always the runtime `tools/list` response.

| Tool | Answers |
|------|---------|
| `analyze_cpu_usage` | "Is there high CPU?" |
| `get_top_cpu_queries` | "Which queries cause high CPU?" |
| `get_sql_cpu_usage_over_time` | "Show CPU trends over time" |
| `get_cpu_by_database` | "Which database uses the most CPU?" |
| `analyze_io_performance` | "Is I/O slow?" |
| `analyze_io_waits` | "Is SQL Server causing slow I/O?" |
| `get_sql_file_io_stats` | "What are per-file read/write latencies?" |
| `get_top_queries_by_reads` | "Which queries do the most reads?" |
| `get_top_queries_by_writes` | "Which queries do the most writes?" |
| `analyze_wait_stats` | "What are the top bottlenecks?" |
| `get_wait_type_distribution` | "What is the request-level wait distribution?" |
| `get_wait_resource_hotspots` | "Which resources have the most contention?" |
| `get_wait_heavy_queries` | "Which queries are wait-bound?" |
| `get_aggregate_waits_and_queries` | "Which queries have the most waits?" |
| `get_waits_for_query` | "What waits did a specific query hit?" |
| `analyze_spinlocks` | "Is there spinlock contention?" |
| `analyze_blocking` | "Who are the head blockers?" |
| `get_blocked_sessions` | "What sessions are blocked?" |
| `get_blocking_chain_tree` | "Show the full blocking chain hierarchy" |
| `get_lock_summary_by_object` | "Which objects have the most lock contention?" |
| `get_top_queries_by_duration` | "What are the slowest queries?" |
| `get_query_execution_details` | "Show each execution of a specific query" |
| `get_statements_in_batch` | "Break a batch into its statements" |
| `get_queries_by_application` | "Which queries come from an application?" |
| `get_performance_by_application` | "Which application consumes the most resources?" |
| `get_missing_indexes` | "What indexes are missing?" |
| `get_table_statistics_health` | "Are statistics stale?" |
| `get_compilation_stats` | "Are compilations/recompilations high?" |
| `get_plan_cache_analysis` | "Is the plan cache bloated with single-use plans?" |
| `get_memory_clerk_distribution` | "How is SQL Server memory used?" |
| `analyze_tracing_overhead` | "Are XEvent/Trace sessions causing overhead?" |
| `get_collection_time_range` | "What is the data collection window?" |
| `get_performance_summary` | "Give me a full health check" |
| `analyze_hadr_health` | "Is Always On / HADR healthy?" |
| `analyze_setup_health` | "Are there SQL Server setup/install problems?" |
| `get_error_log_summary` | "What errors are in the SQL Server error log?" |
| `compare_nexus_databases` | "What is different between two captures?" |
| `list_nexus_tables` | "What tables are available?" |
| `query_nexus_database` | Execute read-only custom SQL query |

---

## Example Copilot Conversation

```
You: "Is there high CPU on this system?"
Copilot: [Calls analyze_cpu_usage]
"Yes, high CPU detected. SOS_SCHEDULER_YIELD shows 45,234 ms/sec/CPU..."

You: "Which queries are causing it?"
Copilot: [Calls get_top_cpu_queries]
"Top CPU query: 1.2M ms — SELECT * FROM Orders WHERE..."

You: "Give me a complete performance summary"
Copilot: [Calls get_performance_summary]
"CPU: elevated | I/O: normal | Blocking: none | Top wait: SOS_SCHEDULER_YIELD..."
```

---

## Technical Details

### Architecture

```
GitHub Copilot (VS Code)
        │ JSON-RPC over stdio
        ▼
SQL Nexus MCP Server (.NET Framework 4.8)
        │ Microsoft.Data.SqlClient 5.2.0
        ▼
SQL Nexus Database
  ├── ReadTrace.tblBatches      (trace query data)
  ├── tbl_REQUESTS              (dm_exec_requests)
  ├── tbl_OS_WAIT_STATS         (dm_os_wait_stats)
  ├── tbl_NOTABLEACTIVEQUERIES  (active query snapshots)
  ├── tbl_HEADBLOCKERSUMMARY / tbl_BLOCKING_CHAINS (blocking analysis)
  ├── tbl_SPINLOCKSTATS         (spinlock stats)
  ├── tbl_FILESTATS            (I/O stats)
  ├── CounterData/CounterDetails (Perfmon)
  └── tbl_MissingIndexes        (index recommendations)
```

### MCP Protocol Flow

```
┌─────────────────────────────────────────────────────┐
│                  STARTUP (once)                     │
│                                                     │
│  Copilot ──── initialize ────────────────► Server   │
│           ◄─── {protocolVersion,                    │
│                 serverInfo, capabilities} ───────── │
│           (version echoed back from request)        │
│                                                     │
│  Copilot ──── notifications/initialized ──► Server  │
│               (notification — no response)          │
│                                                     │
│  Copilot ──── tools/list ────────────────► Server   │
│           ◄─── {tools: [{name, description,         │
│                          inputSchema}, ...]} ─────  │
│                (Copilot caches all advertised tools)│
└─────────────────────────────────────────────────────┘

┌─────────────────────────────────────────────────────┐
│           PER QUESTION (repeated)                   │
│                                                     │
│  User: "Is there high CPU on this system?"          │
│     │                                               │
│     ▼                                               │
│  Copilot matches question → tool descriptions       │
│  (semantic match: "high CPU" → analyze_cpu_usage)   │
│     │                                               │
│     ▼                                               │
│  Copilot extracts parameters → inputSchema          │
│  ("top 5" → top_n: 5)                               │
│     │                                               │
│     ▼                                               │
│  Copilot ──── tools/call ────────────────► Server   │
│               {name: "analyze_cpu_usage",           │
│                arguments: {}}                       │
│     │                                               │
│     ▼                                               │
│  Server executes SQL → SQL Nexus Database           │
│     │                                               │
│     ▼                                               │
│  Server ◄─── {content: [{type: "text",              │
│               text: "{...JSON results...}"}]}       │
│     │                                               │
│     ▼                                               │
│  Copilot interprets JSON → natural language answer  │
└─────────────────────────────────────────────────────┘
```

### Security
- ScriptDom AST validation permits exactly one `SELECT` statement, optionally preceded by a CTE
- Custom query table sources are restricted to named tables, derived tables, joins, `VALUES`, `PIVOT`, and `UNPIVOT`; other table sources, including table-valued functions (also `::fn_*`), are rejected
- Rejects multiple statements, `SELECT INTO`, cross-database and linked-server references, external rowsets, schema-qualified or user-defined scalar functions, variable assignment, sequence mutation, and table or query hints
- Use least-privilege SQL credentials (`db_datareader` on the SQL Nexus database) when SQL Authentication is enabled
- AST validation does not inspect the definitions of named tables, views, or synonyms; restrict SQL permissions and access to external objects and sensitive data accordingly
- Custom queries have a 60-second timeout and return at most 1,000 rows; built-in diagnostics retain their 120-second timeout
- Wraps every diagnostic result in a structured, untrusted-data envelope and neutralizes high-confidence instruction-like content in both JSON values and property names before model inference
- Parses analyzer output once and applies one complete PII scrub at the final response boundary; each log sink independently scrubs the limited fields it writes
- Use a current, well-aligned model and review unexpected tool choices or conclusions; model alignment is defense-in-depth rather than a replacement for the server-side controls

---

## Troubleshooting

### `sqlnexus_MCP` shows ✗ in Copilot CLI `/mcp`
1. Rebuild to ensure the latest binary is in `bin\Release\`
2. Verify the config file has `"type": "stdio"` — required by CLI, not by VS Code
3. Check the `command` path in the CLI config file is correct
4. Restart Copilot CLI after any config or binary change

### "MCP: Open User Configuration" not found
- Update VS Code to the latest version
- Ensure the GitHub Copilot extension is installed and active

### Copilot doesn't use the tools
1. Verify `mcp.json` is saved with the correct exe path (`bin\Release\`)
2. Restart VS Code completely
3. Check VS Code Developer Console: `Help → Toggle Developer Tools → Console`

### Cannot connect to database
1. Verify SQL Server is running and reachable
2. Confirm database name matches your imported SQL Nexus database
3. Test connection in SSMS first
4. Check Windows vs SQL Authentication setting

### Empty results / missing tables
- Import PSSDiag or SQLLogScout data into SQL Nexus first
- `ReadTrace.*` tables only exist after loading a trace file via **File → Load Trace**
- Perfmon tools work with PerfStats data only

### After code changes
```powershell
dotnet build -c Release
# Then restart VS Code to reload the MCP server
```

---

## License

MIT License - Part of the [Microsoft SQL Nexus](https://github.com/microsoft/SqlNexus) project
