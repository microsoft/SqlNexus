# Microsoft.Data.SqlClient upgrade handoff

## Decision and scope

The user intends to make a **separate PR** for the SqlClient upgrade and the issues surfaced during this review. No package upgrade, production changes, or tests have been implemented as part of the review. This file preserves discussion context for a future session; it is not an approved execution plan or proof of compatibility.

SqlNexus targets .NET Framework 4.8. Preserve existing product framework and language constraints. Follow `.github/copilot-instructions.md`, including mandatory behavior tests, security/privacy requirements, case-sensitive SQL compatibility, script hash maintenance, and affected wiki/README updates.

## Evidence and limitations

- The legacy `packages.config` files reviewed reference Microsoft.Data.SqlClient 5.2.2 and Microsoft.Data.SqlClient.SNI 5.2.0.
- `CustomXELImporter` uses a PackageReference to SqlClient 5.2.2. `SqlNexus.McpServer.csproj` was observed referencing 5.2.0.
- The initial NuGet screenshot showed mixed versions including 8.0.0; that screenshot alone does not identify the project using that version. Reinspect actual project files before acting.
- GitHub release notes were retrieved for release lines after 5.2.2 through 8.0.0, including preview notes carrying changes into stable releases.
- The reviewed 8.0.0 notes explicitly support .NET Framework 4.6.2+ on Windows. Modern .NET support is a separate constraint.
- No build, unit tests, SQL integration tests, or clean-machine deployment tests were executed during the review.
- Revalidate release notes, exact package assets, dependencies, and support lifecycle at implementation time. Do not assume 8.0.0 will still be the latest release.

## Sources

- Release index: https://github.com/dotnet/SqlClient/tree/main/release-notes
- 5.2.3: https://github.com/dotnet/SqlClient/blob/main/release-notes/5.2/5.2.3.md
- 7.0 authentication extraction: https://github.com/dotnet/SqlClient/blob/main/release-notes/7.0/7.0.0-preview4.md
- 8.0.0: https://github.com/dotnet/SqlClient/blob/main/release-notes/8.0/8.0.0.md
- Networking migration: https://github.com/dotnet/SqlClient/blob/main/doc/networking-defaults.md

## Upgrade benefits and risks

- Security/servicing and correctness fixes justify considering an upgrade; performance improvements are not guaranteed and some apply only to modern .NET/managed networking.
- 5.2.3 is a smaller patch candidate; 6.1.8 was discussed as a lower-disruption alternative. Neither is recommended without checking current support/security status.
- A direct upgrade is possible; installing every intermediate release is unnecessary, but review all breaking changes crossed.
- In 7.0, Entra authentication moved to `Microsoft.Data.SqlClient.Extensions.Azure`. Windows/SQL authentication does not require that extension. Audit existing direct Azure/IdentityModel references separately; do not remove packages without checking consumers.
- In 8.0, omitted MultiSubnetFailover defaults to true for eligible TCP connections, and TransparentNetworkIPResolution defaults to false on .NET Framework. Windows native SNI may use TCP for an unprefixed remote server without Named Pipes fallback. Test aliases, protocols, named instances, multi-address hosts, and AG listeners as applicable.
- Decide explicitly whether to adopt new networking defaults or preserve old behavior. Compatibility switches are cached; set them before SqlClient use and test different policies in separate processes.
- In 8.0, pooled connection acquisition and login share the Connect Timeout budget. CredentialManager uses Pooling=false, so this change is less relevant to that path; inspect other paths.
- SQL Server 2005 connectivity and Type System Version=SQL Server 2005 are removed in 8.0. Confirm the application's promised server-version support.
- 8.0 changes the driver family AssemblyVersion to 8.0.0.0. Review matching companion versions, strong-name redirects, legacy HintPaths/SNI imports, newer dependencies, and release packaging. Native SNI and Microsoft.SqlServer.Server are independently versioned.
- Newer bulk-copy metadata/mapping behavior warrants exact-data and failure tests.

## Surfaced production issues: investigate separately from driver changes

### CredentialManager

`sqlnexus/CredentialManager.cs`:

- ConnectionString setter copies TrustServerCertificate but does not copy Encrypt. Add a regression test for getter/setter security-setting round trips before deciding the fix.
- Encryption is stored as a bool, which cannot preserve the distinction between Mandatory and Strict. Decide whether strict-mode support is in scope; do not silently claim it is preserved.
- Construction explicitly sets ConnectTimeout=15, Pooling=false, ApplicationName=SqlNexus, encryption, and certificate trust; protect these choices with tests.
- Default constructor currently enables certificate trust. Record as existing behavior and evaluate separately rather than assume it is a secure default.

### Perfmon encryption fallback

`PerfmonImporter/BLGImporter.cs` and `PerfmonImporter/BLGImporterEncryptionTests.cs`:

- Malformed connection strings currently fall back to an unencrypted DSN and log the failure.
- Existing tests call this "fail closed"; disabling encryption is not fail-closed security behavior. Make an explicit security decision, then update code/tests/documentation together if behavior changes.
- Strict is reduced to a boolean relog/DSN encryption flag. Do not equate this mapping with end-to-end Strict TLS enforcement.
- Add logging tests with synthetic secrets; exception text is not automatically safe merely because the full connection string is not logged.

## Existing test coverage

Test root: `TestingInfrastructure/UnitTests/SqlNexus.UnitTests/`.

- SDK-style MSTest project targets net48 and C# 7.3; signed with the shared key. Signed product internals require a public-key-qualified InternalsVisibleTo.
- No direct CredentialManager tests were found.
- `BulkLoadEx/BulkLoadRowsetTests.cs`: three AppendContinuationNote formatting tests; no actual bulk-copy coverage.
- `NexusInterfaces/CSqlTests.cs`: batch parsing, not database execution.
- `SqlNexus.McpServer/SqlConnectionSecurityTests.cs`: secure defaults, Optional/Mandatory/Strict, bypass policy, invalid options, missing credentials, and secret-free warnings.
- `PerfmonImporter/BLGImporterEncryptionTests.cs`: encryption modes, certificate trust, malformed-input fallback.
- `PerfmonImporter/DSNCreatorTests.cs`: DSN flags and driver preference.
- Rowset DateTime tests cover conversion boundaries but do not prove SQL storage fidelity.
- `CustomXELImporterIntegrationTests`: exact stored data/schema, replacement, append, rollback, and blocked-operation cancellation, with isolated opt-in databases.
- SQL cases in `TracePostProcessingPrerequisitesTests`: useful existing post-processing regression gate.
- `McpServerSqlIntegrationTests`: opt-in validation of advertised MCP tools against configured SQL Server.
- Existing report tests reviewed largely cover source/configuration contracts, not end-to-end report rendering against SQL Server.

## Proposed fast unit tests

### Add sqlnexus/CredentialManagerTests.cs

- Windows authentication excludes SQL credentials.
- SQL credentials round-trip, including punctuation, without injecting extra connection options.
- Missing SQL username/password is rejected.
- Encryption and certificate trust match explicit settings.
- Pooling, timeout, database, and application name remain intentional.
- ConnectionString setter/getter round trips preserve security settings; add regression for missing Encrypt assignment.
- Test any explicit networking policy once selected, rather than freezing incidental provider defaults.

### Extend existing security and Perfmon tests

- Prefer exact SqlConnectionEncryptOption assertions where mode matters.
- Adversarial synthetic server/database/credential values cannot inject connection options.
- BLG omitted Encrypt, legacy True/False, null/empty, and invalid tokens.
- Capturing logger proves failures are visible without revealing synthetic credentials.
- Update malformed-input fallback tests only after choosing secure intended behavior.

## Proposed SQL integration tests

Add `BulkLoadEx/BulkLoadRowsetIntegrationTests.cs` with an explicit opt-in category and isolated, disposable database fixtures:

- GetNewRow/InsertRow/Flush/Close lifecycle.
- Small configured buffer boundary triggers automatic flush.
- Empty and repeated flushes.
- Exact Unicode, null, decimal, binary, and supported date/time storage fidelity.
- Schema-qualified destinations, implicit/ordinal mappings used by production, and exact identifier case.
- Missing/incompatible destinations surface failures; do not assume all failed bulk operations are atomic without a transaction contract.
- Case-sensitive collation validation.

BulkLoadRowset opens SQL in its constructor. Unit isolation would require a deliberate production seam/refactor; mocks cannot certify SqlClient/native behavior.

Connection integration matrix:

- Windows and SQL authentication.
- Valid, untrusted, and hostname-mismatched certificates; explicitly permitted bypass.
- TCP, named instances, aliases, Named Pipes, AG listeners where supported.
- Pool contention/timeouts for pooling-enabled paths, with bounded tolerances and no brittle exact timings.
- Required server-version matrix and representative import/report workflows.

Reuse existing Custom XEL, trace post-processing, and MCP integration gates. Missing fixtures/inconclusive results mean **unvalidated**, not certified. Do not run database-creating tests against a server without authorized opt-in.

## Proposed deployment checks

- Project/package consistency across legacy and PackageReference projects.
- Correct binding redirects and native SNI artifacts for supported architectures.
- Load importers and open a connection from the release/package directory in a clean environment.
- Do not rely solely on successful test-host assembly loading; the test host can mask deployment problems.
- Separate packaging/smoke tests from deterministic unit tests.

## Suggested future PR sequence

1. Reinspect current repository/package state and choose an exact supported target and networking policy.
2. Add fast tests and regressions for surfaced issues; decide scope of security fixes.
3. Add bulk-load integration coverage and deployment checks.
4. Establish current-driver baseline using existing and new gates.
5. Upgrade all affected references/dependencies consistently; fix scoped issues with tests.
6. Repeat tests on the target driver and compare exact data, failures, connection behavior, and packaged deployment.
7. Update `TestingInfrastructure/README.md`, affected Wiki pages and component READMEs. Update script allowlist hashes only if covered scripts change.
8. PR description should distinguish driver migration from pre-existing fixes, explain data handling, and list passed/failed/skipped/unvalidated scenarios.

No automatic upgrade should begin merely because this note exists. Resume only when the user requests implementation.
