# MangaReaderV3 - Planned Improvements & Features

This file tracks planned improvements and feature ideas. Check items off as they're completed.

---

## Bugs & Issues

### Critical

- [x] **[Search] Fix OR operator — completely broken (not SQL-translatable)**
      `ApplyOrTokens()` calls C# method `MatchesToken()` inside a LINQ expression. EF Core cannot translate this to SQL — any query using the `~` (OR) operator will throw `NotSupportedException` at runtime. Needs rewrite with Expression trees or split queries.
  - File: `Services/Search/SearchQueryBuilder.cs:116-148`

- [x] **[Security] Fix IDOR in reading session end endpoint**
      `ReadingProgressController.EndSession` allows ending sessions by `sessionId` without validating ownership. Require `UserId` check in repository query.
  - Files: `Controllers/ReadingProgressController.cs`, `Data/Repositories/ReadingProgressRepository.cs`

- [x] **[Security] Prevent path traversal in uploaded file save path**
      `SaveFileAsync` combines `_baseDirectory` with untrusted `file.FileName` directly. Normalize to basename and sanitize before writing.
  - File: `Services/FileProcessingService.cs`

- [x] **[Messaging] RegenerateThumbnail publishes wrong property name + missing FilePath**
      Two places publish `IProcessMangaThumbnailJob` with `ForceRegenerate = true` but the contract expects `ForceUpdate`. Also missing required `FilePath` property — MassTransit silently defaults to `null`/`false`, so the consumer receives incomplete data.
  - Files: `Data/Messaging/Consumers/MaintenanceConsumers.cs:222-226`, `Controllers/MaintenanceController.cs:312-316`

- [x] **[Security] No zip bomb protection in archive processing**
      Archives are opened and extracted without compression ratio validation or decompressed size limits. `ArchiveContext.OpenEntryStream()` copies entire entry to `MemoryStream` with no size check — a zip bomb can exhaust memory/disk.
  - Files: `Services/ArchiveContext.cs:114-120`, `Services/FileProcessingService.cs`, `Services/ArchiveService.cs`

- [x] **[Security] No path traversal validation on archive entry keys**
      SharpCompress entries with keys like `../../etc/passwd` are not explicitly rejected. No validation that entry paths stay within expected directory boundaries during thumbnail extraction or page serving.
  - Files: `Services/ArchiveContext.cs`, `Services/FileProcessingService.cs`

- [x] **[Security] No rate limiting on authentication endpoints**
      Login and registration endpoints have no per-IP rate limiting. Account lockout (5 attempts/15min) only protects per-account; attackers can brute force across multiple accounts simultaneously or spam registrations. `IRateLimiterService` exists but is not applied to auth endpoints.
  - File: `Controllers/AuthController.cs:40-88, 98-125`

### High

- [x] **[Security] Lock down anonymous category creation endpoint**
      `POST /api/Manga/categories/ensure` mutates database state but is not protected by `[Authorize]`. Restrict to authenticated/admin users or move to admin API.
  - File: `Controllers/MangaController.cs:293-315`

- [x] **[Security] Protect TypeScript client regeneration endpoint**
      `POST /api/TypeScriptClient/regenerate` is currently unauthenticated and performs expensive OpenAPI fetch + code generation + file write. Add admin authorization and rate limiting.
  - File: `Controllers/TypeScriptClientController.cs:64-136`

- [x] **[Security] Avoid host-header driven internal fetch in TypeScript regeneration**
      Regeneration builds `swaggerUrl` from `Request.Host` and fetches it with `HttpClient`; in some proxy setups this can be manipulated. Use trusted configured base URL instead.
  - File: Controllers/TypeScriptClientController.cs:75-83

- [x] **[Security] Harden backup download path validation**
      `StartsWith(fullBackupPath)` can be bypassed by prefix collisions (e.g. `Backups2`). Validate canonical path with trailing separator boundary.
  - File: `Controllers/BackupController.cs`

- [x] **[Stability] Fix DbContext lifetime/disposal bug in DatabaseQuery + MangaRepository**
      `CreateContextAsync` reuses AsyncLocal context while many repository methods wrap returned context in `using`; nested calls can dispose shared context and cause `ObjectDisposedException`.
  - Files: `Data/Context/DatabaseQuery.cs`, `Data/Repositories/MangaRepository.cs`

- [x] **[Reliability] Fix FileSystemWatcher extension filtering**
      `watcher.Filter` is set to pipe-joined patterns (`*.zip|*.cbz|...`) but `FileSystemWatcher.Filter` expects a single pattern. Replace with robust extension checks in handler and/or multiple watchers.
  - File: `Services/MangaDirectoryWatcherService.cs`

- [x] **[Security] Enforce lockout in login flow**
      Login uses `UserManager.CheckPasswordAsync` directly, bypassing lockout-aware sign-in behavior. Migrate to lockout-aware flow.
  - File: `Controllers/AuthController.cs`

- [x] **[Security] Token refresh doesn't invalidate old refresh token**
      When generating new tokens in `RefreshToken`, the old refresh token remains valid until natural expiry. A leaked token can be reused indefinitely.
  - File: `Controllers/AuthController.cs:138-169`

- [x] **[Thread Safety] List\<long\> mutated inside ConcurrentDictionary.AddOrUpdate lambda**
      `PerformanceMetricsService.RecordMetric` modifies a `List<long>` (Add + RemoveAt) inside an update lambda without synchronization. Multiple threads can corrupt the list.
  - File: `Services/PerformanceMetricsService.cs:56-66`

- [x] **[Data Integrity] Inconsistent DeleteBehavior causes partial Manga deletion**
      `UserReadingProgress`, `UserReadingSession`, `MangaSource`, `MangaChapterLink` use `Cascade`, but `Favorite`, `MangaTag`, `MangaAuthor`, etc. use `Restrict`. Deleting a Manga cascades some children but fails on FK constraints for others, leaving partially deleted records.
  - File: `Data/Context/DbContext.cs` (relationship configurations in `OnModelCreating`)

- [x] **[Observability] Backup consumers not tracked in JobHistory table**
      `CreateBackupConsumer`, `RestoreBackupConsumer`, `ImportOldBackupConsumer` only use `IPendingJobService` and SignalR. They don't write to the JobHistory table, so backup operations are invisible in the Job History UI.
  - File: `Data/Messaging/Consumers/BackupConsumers.cs`

- [x] **[Input Validation] ReadingProgressController pagination unbounded**
      `GetAllProgress` and `GetSessionHistory` accept `page`/`pageSize` without validation. A client can request `pageSize=999999`.
  - File: `Controllers/ReadingProgressController.cs:27-32, 133-138`

- [x] **[Input Validation] MangaController.GetAll() returns all manga without pagination**
      No limit on result set size. With 10k+ manga, this serializes massive responses consuming memory and bandwidth.
  - File: `Controllers/MangaController.cs:56-64`

- [x] **[Security] Block soft-deleted users from authenticating**
      Login currently validates credentials with `CheckPasswordAsync` and does not explicitly reject users marked `IsDeleted = true`. Soft-deleted accounts can still obtain fresh JWT/refresh tokens.
  - Files: `Controllers/AuthController.cs`, `Controllers/UserManagementController.cs`, `Data/Models/User.cs`

- [x] **[Data Loss] MangaMapper.ToDto() missing API processing fields**
      `IsApiProcessed`, `LastApiProcessed`, `ApiSource`, `ApiProcessingFailed`, `ApiProcessingError` exist on both `Manga` entity and `MangaDTO` but are never mapped in either direction. API metadata is silently lost during conversion.
  - File: `Data/Mappers/MangaMapper.cs`

- [x] **[Security] Swagger/OpenAPI documentation exposed in production**
      `UseNSwagDocumentation()` is called unconditionally (comment: "In production, we still want the API documentation"). Exposes full API schema, endpoint details, and a demo HTML page with a login form to attackers.
  - Files: `Program.cs:564`, `Extensions/NSwagExtensions.cs:49-82`

- [x] **[Reliability] Redis failure silently falls back to in-memory cache**
      If Redis connection fails at startup, the code swallows the exception and registers `AddDistributedMemoryCache()`. In production, this degrades caching silently — distributed cache is lost in clustered scenarios.
  - File: `Program.cs:205-237`

- [x] **[Error Handling] JSON converters swallow all deserialization exceptions**
      `MangaDtoConverter` and `MangaConverter` have empty `catch (Exception) { reader.Skip(); }` blocks with "Log the exception if needed" comments. Serialization failures are completely invisible.
  - Files: `Utils/MangaDtoConverter.cs:148-152`, `Utils/MangaConverter.cs:184-188`

- [x] **[Security] NotificationHub SignalR methods lack authorization**
      `SendProgress`, `SendMaintenanceProgress`, `SendMaintenanceCompleted` are public hub methods with no `[Authorize]` attribute. Any connected client can broadcast fake progress/completion messages to all users.
  - File: `Hubs/NotificationHub.cs:15-52`

- [x] **[Data Integrity] Partial restore leaves DB inconsistent (no transaction)**
      `ProcessRestoreBatchAsync()` calls `SaveChangesAsync()` for manga, then `ProcessBulkRelationshipsAsync()` for relationships. If relationships fail, manga are committed without their tags/authors/artists. No transaction wrapper or rollback mechanism.
  - File: `Services/BackupService.cs:349-369`

- [x] **[Search] Parody exclusion misses direct Parodies field**
      Inclusion filter (`ApplyParodyFilter`) checks both `MangaSeries` AND `Parodies` field. But exclusion (`ApplyExclusionToken` case "parody") only checks `MangaSeries`, so `-parody:naruto` won't exclude manga with "naruto" in the Parodies list.
  - File: `Services/Search/SearchQueryBuilder.cs:96-97` vs `173-179`

- [x] **[Search] Exclusion handler missing multiple namespaces**
      `ApplyExclusionToken()` is missing cases for `magazine`, `other`, `mixed`, `title`, `character`, and `group`. These fall through to the default case which searches title/tags instead. Inclusion handles all these namespaces correctly.
  - File: `Services/Search/SearchQueryBuilder.cs:84-114`

- [x] **[Search] MatchesToken only handles 4 of 12+ namespaces**
      The `MatchesToken()` helper (used by OR logic) only implements `artist`, `language`, `tag`, `category`. Missing: `author`, `group`, `parody`, `character`, `female`, `male`, `other`, `mixed`, `magazine`, `event`, `title`. OR queries with these namespaces silently fall back to title/tag search.
  - File: `Services/Search/SearchQueryBuilder.cs:131-148`

- [x] **[Security] Account enumeration via registration error messages**
      Registration returns distinct messages for "email already exists" vs "username already taken", allowing attackers to enumerate valid accounts and email addresses.
  - File: `Controllers/AuthController.cs:51-63`

- [ ] **[Security] No password change or reset endpoint**
      Users cannot change their own password or recover a forgotten password. Only admin can lock/unlock accounts. Compromised accounts cannot be self-remediated.
  - File: `Controllers/AuthController.cs`

- [x] **[Security] No backup JSON format/size validation before restore**
      Restore accepts user-provided backup file without validating JSON schema, file size limits, or backup version compatibility. `JsonDocument.ParseAsync()` on a malicious file could cause memory exhaustion.
  - File: `Services/BackupService.cs:158-346`

- [x] **[Reliability] Corrupt archive handling returns empty thumbnails silently**
      `CreateAllMangaThumbnailsAsync()` catches archive corruption exceptions and returns empty list `[]`. Manga is marked as processed but has NO thumbnails — subsequent page retrieval fails with no indication of corruption.
  - File: `Services/FileProcessingService.cs:438-447`

- [x] **[Security] MD5 used for file deduplication — collision risk**
      MD5 has known collision vulnerabilities. For 50k+ files, collision probability increases. Two different files with same MD5 hash get incorrectly deduplicated, sharing thumbnails and metadata.
  - File: `Services/FileProcessingService.cs:60-66, 102-106`

- [x] **[Race Condition] ArchivePool eviction removes entry before CAS succeeds**
      `PrunePool()` calls `_pool.TryRemove()` on a candidate with refcount==0, then does a CAS check. If another thread increments refcount between TryRemove and CAS, the entry is removed from pool but CAS fails — causing a leaked MemoryMappedFile and duplicate handle creation on next access.
  - File: `Services/ArchivePool.cs:141-171`

- [x] **[Race Condition] Multiple active reading sessions per user+manga — no unique constraint**
      No constraint prevents concurrent active sessions for the same user+manga. `GetActiveSessionAsync` returns latest by `StartedAt` but duplicates accumulate. DB index allows multiple NULL `EndedAt` values. Orphaned sessions skew reading time metrics.
  - Files: `Data/Repositories/ReadingProgressRepository.cs:119-134`, `Data/Context/DbContext.cs:507`

- [x] **[Race Condition] TOCTOU in session ending — no optimistic concurrency**
      `EndSessionAsync` fetches session, checks `EndedAt` in memory, then saves. Between fetch and save, another request can end the same session. No concurrency token prevents double-end.
  - File: `Data/Repositories/ReadingProgressRepository.cs:136-151`

- [x] **[Memory Leak] JobHistoryObserver.\_activeJobs entries never removed if PostConsume/ConsumeFault don't fire**
      If message deserialization fails or consumer dies ungracefully (OOM, StackOverflow), neither `PostConsume()` nor `ConsumeFault()` fires. The `_activeJobs` ConcurrentDictionary entry is never removed, causing unbounded memory growth over weeks of operation.
  - File: `Monitoring/JobHistoryObserver.cs:20, 106, 157, 189`

- [x] **[Data Integrity] JobHistory table grows unbounded — no retention policy**
      No automatic cleanup, archival, or TTL on the `JobHistory` table. At ~2,400 rows/day, queries degrade over time. `PurgeJobHistoryAsync()` exists but is manual-only.
  - Files: `Services/JobHistoryService.cs`, `Data/Repositories/MaintenanceRepository.cs:824-850`

- [x] **[Data Integrity] NULL key normalization mismatch in MangaRelationshipHandler bulk vs single-row**
      Single-row upserts normalize `Prefix` to empty string (`?? string.Empty`), but bulk operations use raw nullable values as dictionary keys. Lookups fail ~50% of the time when source has NULL Prefix but mapping has empty string, silently dropping manga-tag associations.
  - File: `Data/Services/MangaRelationshipHandler.cs:106-114 vs 546-549, 579`

- [x] **[Data Integrity] Bulk relationship processing not wrapped in transaction**
      `ProcessBulkRelationshipsAsync()` runs 8 separate bulk operations (tags, authors, artists, events, groups, series, magazines, characters) without a transaction. If operation #3 fails, operations #1-2 are committed, leaving partial relationship data.
  - File: `Data/Services/MangaRelationshipHandler.cs:487-533`

- [x] **[Race Condition] PendingJob status transitions have no optimistic concurrency**
      `PendingJob.Status` field has no concurrency token. `StartJobAsync()`, `FailJobAsync()`, and `MarkStaleJobsAsync()` can race, causing lost updates (e.g., job marked "Stale" while consumer just completed it).
  - File: `Services/PendingJobService.cs:109-137, 182-208, 214-250`

- [x] **[Frontend] JwtHandler localStorage access has no try-catch**
      Multiple JS interop calls to `localStorage.getItem`/`removeItem` have no error handling. If localStorage is blocked (private browsing, strict CSP), the exception propagates and breaks the entire auth flow with no fallback.
  - File: `MangaReaderV3Web/Identity/JwtHandler.cs:25, 32, 48`

- [ ] **[Frontend] JWT refresh token flow not implemented — users logged out on expiry**
      `JwtHandler` checks if token is expired and removes it but never attempts to refresh. `RefreshToken` property exists in `TokenResponse` but is unused. Users are abruptly logged out after 60 minutes.
  - Files: `MangaReaderV3Web/Identity/JwtHandler.cs:29-35`, `MangaReaderV3Web/Identity/JwtAuthenticationStateProvider.cs`

- [x] **[Performance] N+1 queries in UserManagementRepository.GetUsersAsync**
      For each user in a page, `GetRolesAsync()` + `GetUserStatsAsync()` execute separate DB queries. 20 users per page = ~120 round trips. Should use eager loading or batched queries.
  - File: `Data/Repositories/UserManagementRepository.cs:61-82`

### Medium

- [x] **[Reliability] Maintenance job status endpoint can return false negatives**
      `GetJobStatus` checks `IsJobPendingAsync(jobType, jobType.ToLowerInvariant())`, but maintenance consumers use fixed reference IDs (`health-check`, `orphan-cleanup`, `category-repair`). Status can show "NotFound" while jobs are running.
  - Files: `Controllers/MaintenanceController.cs:409-417`, `Data/Messaging/Consumers/MaintenanceConsumers.cs`

- [x] **[Path Handling] Directory scope checks use naive prefix matching**
      Directory filtering uses `StartsWith(normalizedPath)` and can over-match sibling paths (e.g. `C:\Manga2` matching `C:\Manga`). Enforce path-segment boundaries.
  - File: `Data/Repositories/MaintenanceRepository.cs:108-114, 572-578`

- [x] **[Auth/UI Consistency] JWT role claim parsing is brittle for array payloads**
      JWT claims are deserialized as `Dictionary<string, object>` and converted via `.ToString()`, which can collapse multi-role arrays into a single value and break `IsInRole("Admin")` checks in UI.
  - File: MangaReaderV3Web/Identity/JwtAuthenticationStateProvider.cs:191-197

- [x] **[Frontend] Guard malformed JWT handling in request handler**
      `JwtHandler.IsTokenExpired` calls `ReadJwtToken` without exception handling; malformed token in localStorage can break outbound requests.
  - File: `MangaReaderV3Web/Identity/JwtHandler.cs`

- [x] **[Stability] Fix possible null dereference when logging archive entries**
      `Path.GetExtension(entry.Key).ToLowerInvariant()` can dereference null `entry.Key`.
  - File: `Services/ArchiveService.cs`

- [x] **[Filesystem] Preserve UNC/network path semantics in path normalizer**
      Duplicate separator collapsing can corrupt UNC paths (`\\server\share`). Keep UNC prefix semantics intact.
  - File: `Services/FileProcessingHelper.cs`

- [x] **[Error Handling] MaintenanceOperations.razor swallows exceptions on destructive ops**
      Empty `catch { }` block during purge/delete operations means admins won't know if the operation failed.
  - File: `MangaReaderV3Web/Pages/Admin/MaintenanceOperations.razor:572`

- [x] **[Error Handling] Multiple silent catch blocks in Blazor pages**
      Empty `catch { }` blocks swallow errors in: `MangaReader.razor:1068` (JS interop cleanup), `MangaList.razor:1287-1310` (favorites/progress loading), `CookieAuthenticationStateProvider.cs:128` (auth state). Users get no feedback when these fail.

- [x] **[Resource Leak] ArchiveContext/ArchiveService return MemoryStream without RecyclableMemoryStreamManager**
      `OpenEntryStream()` and `ExtractZipEntryAsync/ExtractRarEntryAsync` allocate `new MemoryStream()` instead of using the pooled `RecyclableMemoryStreamManager`, causing GC pressure under load.
  - Files: `Services/ArchiveContext.cs:109-121`, `Services/ArchiveService.cs:387-439`

- [x] **[Race Condition] MangaDirectoryWatcherService directory removal race**
      `RemoveDirectory` removes from `_watchedDirectories` then `_watchers` in separate steps. A file system event between these steps can trigger the handler against stale state.
  - File: `Services/MangaDirectoryWatcherService.cs:76-98`

- [x] **[Security] DatabaseQuery.FromSqlRaw only blocks DROP statements**
      SQL validation checks for "DROP" but not UPDATE, DELETE, TRUNCATE, ALTER, or EXEC. Insufficient for defense-in-depth.
  - File: `Data/Context/DatabaseQuery.cs:306-316`

- [x] **[Performance] MaintenanceRepository.GetEmptyCategoriesCountAsync uses correlated subquery**
      `.Where(c => !context.Mangas.Any(m => m.CategoryId == c.CategoryId))` executes a subquery per category. EF Core translates `!Any()` to efficient `NOT EXISTS` — no change needed.
  - File: `Data/Repositories/MaintenanceRepository.cs:62-64`

- [x] **[Performance] Missing indexes on frequently filtered columns**
      `UserReadingProgress.IsCompleted` (queried in GetUserStats), `Favorite(UserId, FavoriteCategoryId)` composite, and `MangaChapterLink.ChapterGroupId` lack dedicated indexes.
  - File: `Data/Context/DbContext.cs`

- [x] **[Input Validation] Missing length/range validation on multiple endpoints**
      `SystemConfigController` key parameter unbounded; `FavoritesController` category name no max length; `JobHistoryController` limit no maximum; `GetSearchSuggestions` limitPerType no cap.
  - Files: `Controllers/SystemConfigController.cs`, `Controllers/FavoritesController.cs`, `Controllers/JobHistoryController.cs`, `Controllers/MangaController.cs`

- [x] **[Input Validation] MangaController download endpoint has no file size limit**
      Added 4GB file size limit check before streaming download.
  - File: `Controllers/MangaController.cs:641-670`

- [x] **[UX] Dashboard.razor hardcoded external URLs**
      RabbitMQ (`localhost:8082`) and RedisInsight (`localhost:8083`) links are hardcoded. Wrong in production/remote environments.
  - File: `MangaReaderV3Web/Pages/Admin/Dashboard.razor:89-92`

- [x] **[Observability] ProcessMangaBatchConsumer not tracked in JobHistory**
      The observer skips it (self-managed), but the consumer only uses `IPendingJobService`, not `IJobHistoryService`. Batch jobs don't appear in Job History.
  - File: `Data/Messaging/Consumers/ProcessMangaBatchConsumer.cs`

- [x] **[Consistency] BackupConsumers use string literals instead of JobTypes constants**
      `"CreateBackup"`, `"RestoreBackup"`, `"ImportOldBackup"` hardcoded instead of `JobTypes.*` constants.
  - File: `Data/Messaging/Consumers/BackupConsumers.cs:32, 77, 127`

- [x] **[Consistency] Inconsistent error response formats across controllers**
      Migrated all `NotFound("string")` calls to `this.ApiNotFound(...)` for consistent structured error responses across 7 controllers.

- [x] **[Maintenance] Purge endpoints bypass queue/pending/history pipeline**
      Added job history tracking (`StartJobAsync`/`CompleteJobAsync`) to all 5 purge endpoints so operations appear in Job History UI. Kept synchronous execution for admin UX.
  - File: `Controllers/MaintenanceController.cs`

- [x] **[Data Integrity] User management role filtering is applied after pagination**
      `GetUsersAsync` applies role filtering after page slicing, producing incorrect `TotalCount`/`TotalPages` and missing users that should appear on earlier pages.
  - File: `Data/Repositories/UserManagementRepository.cs`

- [x] **[Reliability] Stale thumbnail regeneration ignores pending-job dedupe result**
      `RegenerateStaleThumbnailsAsync` calls `TryAddPendingJobAsync(...)` but ignores the returned boolean and publishes anyway, allowing duplicate thumbnail jobs for the same manga.
  - File: `Controllers/QueueManagementController.cs`

- [x] **[Maintenance] Add queued orphan thumbnail prune operation and repository cleanup**
      Added `POST /api/maintenance/prune/orphan-thumbnails` with confirmation guard that queues `PruneOrphanThumbnails` job (pending-job dedupe + job history + SignalR completion via consumer) and repository logic that deletes only thumbnail files not referenced by manga rows.
  - Files: `Controllers/MaintenanceController.cs`, `Data/Messaging/Contracts/IMaintenanceJobs.cs`, `Data/Messaging/Consumers/MaintenanceConsumers.cs`, `Data/JobTypes.cs`, `Data/Repositories/MaintenanceRepository.cs`, `Data/Interfaces/IMaintenanceRepository.cs`, `Program.cs`, `Test/Integration/Repositories/MaintenanceRepositoryTests.cs`, `Test/Integration/Controllers/MaintenanceControllerIntegrationTests.cs`

- [x] **[Data Integrity] Favorite categories are ambiguous by name per user**
      Favorite category lookup paths use category name matching without a per-user unique `(UserId, Name)` constraint, so duplicate names can cause adds/removes to target an unintended category.
  - Files: `Controllers/FavoritesController.cs`, `Data/Context/DbContext.cs`

- [x] **[Error Handling] Chapter/source write endpoints can bubble FK errors as 500**
      Chapter linking and source creation paths do not pre-validate referenced IDs before `SaveChangesAsync`; invalid IDs can become database FK exceptions and return 500 instead of clean 4xx responses.
  - Files: `Controllers/ChapterGroupController.cs`, `Data/Repositories/ChapterGroupRepository.cs`, `Data/Repositories/MangaSourceRepository.cs`

- [x] **[Input Validation] Reading progress/session page values are not range-validated**
      `CurrentPage`, `StartPage`, and `EndPage` accept negative/out-of-range values and are persisted directly, corrupting progress/session metrics.
  - Files: `Controllers/ReadingProgressController.cs`, `Data/Models/DTO/UserReadingProgressDTO.cs`, `Data/Models/DTO/UserReadingSessionDTO.cs`, `Data/Repositories/ReadingProgressRepository.cs`

- [x] **[Security] JWT `RequireHttpsMetadata = false` hardcoded for all environments**
      Not environment-conditional. While acceptable behind a reverse proxy, it should be `true` in production to enforce HTTPS for token validation metadata.
  - File: `Program.cs:525`

- [x] **[Security] CORS allows `AllowAnyMethod()` and `AllowAnyHeader()` in production**
      Even with restricted origins, the policy permits all HTTP methods and headers. Should restrict to needed methods (GET, POST, PUT, DELETE) and specific headers (Content-Type, Authorization).
  - File: `Program.cs:156-160`

- [x] **[Security] Hangfire dashboard relies only on localhost IP check**
      Uses `LocalRequestsOnlyAuthorizationFilter()` in production, which can fail behind reverse proxies with X-Forwarded-For headers. No JWT/session authentication required.
  - File: `Program.cs:689-694`

- [x] **[Stability] GlobalExceptionHandlingMiddleware doesn't check Response.HasStarted**
      Sets `ContentType` and status code without checking if headers were already sent. If the response has started streaming, this throws an unhandled exception.
  - File: `Middleware/GlobalExceptionHandlingMiddleware.cs`

- [x] **[Frontend] JS reader event listener cleanup may miss handlers**
      `unregisterListeners()` removes handlers by stored references, but `dragstart` listener added in `setupDragScroll()` is never unregistered. Touch event listeners added with `{ passive: false }` options won't match `removeEventListener` without the same options.
  - File: `MangaReaderV3Web/wwwroot/js/reader.js:46-64`

- [x] **[Testing] No unit/integration tests for any MassTransit consumer**
      All 10+ consumers (`ScanDirectoryConsumer`, `ProcessMangaFileConsumer`, `ProcessMangaBatchConsumer`, `BackupConsumers`, `MaintenanceConsumers`, etc.) have zero dedicated test coverage. MassTransit test harness is configured but unused.
  - File: `Test/Integration/IntegrationTestBase.cs:346-369` (harness setup exists but no consumer tests)

- [x] **[Testing] SystemConfigService mock returns default for all keys**
      Added 12 key-specific config overrides matching production seeded values. Fallback still returns caller's default for unknown keys.
  - File: `Test/Integration/IntegrationTestBase.cs:180-190`

- [x] **[Search] ILike wildcard characters not escaped in user search terms**
      `GetLikePattern()` doesn't escape `%` and `_` in user-provided terms before building SQL LIKE patterns. Searching for `obj_id` becomes `%obj_id%` where `_` matches any character, returning false positives like `objXid`.
  - File: `Services/Search/SearchQueryBuilder.cs:254-268`

- [x] **[Search] No query string length limit**
      No check for excessively long query strings. A 10MB query string could cause memory exhaustion in the tokenizer (building massive `StringBuilder`).
  - File: `Services/Search/SearchQueryParser.cs:116-135`

- [x] **[Input Validation] AdvancedSearchRequest array sizes unbounded**
      `TagIds`, `AuthorIds`, `ArtistIds`, `CategoryIds`, `SeriesIds` arrays have no size limits. Massive arrays cause cache key explosion, cartesian product in query, and memory exhaustion in `string.Join()`.
  - File: `Controllers/MangaController.cs:405-434`

- [x] **[Data Integrity] No locking between concurrent backup and restore**
      If CreateBackupJob and RestoreBackupJob run concurrently, backup reads while restore inserts, producing inconsistent snapshots. No distributed lock or mutual exclusion.
  - Files: `Services/BackupService.cs`, `Data/Messaging/Consumers/BackupConsumers.cs`

- [x] **[Resource Leak] Temp backup upload files never cleaned up**
      `UploadTempBackup()` creates temp files in `Backups/temp/` but never deletes them on error or after restore. No cleanup task exists for stale temp files.
  - File: `Controllers/BackupController.cs:177-230`

- [x] **[Performance] Large restore loads all file paths into memory**
      Acceptable: ~20-30MB RAM for 50k file paths in HashSet. Streaming approach would add significant complexity for minimal benefit.
  - File: `Services/BackupService.cs:204-208`

- [x] **[Reliability] Partial hashing (>100MB files) creates false dedup positives**
      Files larger than 100MB use partial hashing (first 1MB + last 1MB + size). Two large files with identical first/last megabytes but different middles hash identically, causing incorrect deduplication.
  - File: `Services/FileProcessingService.cs:70-107`

- [x] **[Security] Weak password requirements (6 character minimum)**
      `Registration.cs` allows 6-character minimum passwords. Combined with no rate limiting, this makes brute force feasible. NIST recommends 12+ characters.
  - Files: `Data/Models/Registration.cs:12`, `Program.cs:488-492`

- [x] **[Resource Leak] RecyclableMemoryStream leaked on exception in page serving**
      `GetPageStreamAsync()` allocates a `RecyclableMemoryStream` (line 119) but it's not in a `using` block. If `CopyToAsync` throws on a corrupted archive entry, the stream is never returned to the pool.
  - File: `Services/MangaPageService.cs:119-132`

- [x] **[Reliability] Cron expression not validated before Hangfire registration**
      Stale job check cron is built from `SystemConfig` value (`$"*/{minutes} * * * *"`). If value is 0 (invalid cron) or >59 (malformed), Hangfire crashes at registration. No try-catch or range validation.
  - File: `Program.cs:728-734`

- [x] **[Reliability] PendingJobService catches DbUpdateException too broadly**
      `TryAddPendingJobAsync` catches `DbUpdateException` and treats it as "job already pending". This also catches connection timeouts, deadlocks, and other DB errors — silently returning `false` instead of propagating.
  - File: `Services/PendingJobService.cs:26-64`

- [x] **[Data Integrity] Favorite duplicate check has race condition — no unique constraint**
      `AddFavoriteAsync` checks for existing favorite then inserts. Between check and insert, a concurrent request can add the same favorite. No unique constraint on `(MangaId, FavoriteCategoryId, UserId)` prevents duplicates.
  - File: `Data/Repositories/FavoriteRepository.cs:73-88`

- [x] **[Input Validation] GetMyFavorites returns ALL favorites without pagination**
      `GetMyFavorites` endpoint returns every favorite for a user with no limit. A user with 10,000+ favorites loads everything into memory in one response.
  - File: `Controllers/FavoritesController.cs:71-76`

- [x] **[Performance] N+1 UPDATE in MangaRepository bulk rating updates**
      Loop executes one UPDATE per manga instead of batching. 1000 ratings = 1000 round trips. Should use batch UPDATE with CASE statement.
  - File: `Data/Repositories/MangaRepository.cs:2439-2447, 2466-2474`

- [x] **[Performance] NaturalStringComparer uses Regex per comparison**
      Page sorting in archives calls `Regex.Replace()` on every comparison. For 10,000 pages, sorting calls this ~130,000 times. Now uses compiled static Regex.
  - File: `Services/MangaPageService.cs` (NaturalStringComparer)

- [x] **[Reliability] No archive format magic bytes validation**
      Added `ValidateArchiveMagicBytes` method that checks ZIP (`0x504B`) and RAR (`0x526172`) headers before processing. Logs warning on mismatch.
  - File: `Services/ArchiveService.cs:32-50`

- [x] **[Frontend] Timer callbacks race in MangaList hover popover**
      `_hoverTimer` and `_hideTimer` are recreated without disposing the old timer first (lines 1384, 1411, 1445). Concurrent timer callbacks from old and new instances race when setting `_hoveredMangaId`, causing popover visibility glitches.
  - File: `MangaReaderV3Web/Pages/MangaList.razor:1374-1462`

- [x] **[Frontend] Reader progress save not awaited before navigation**
      `NavigateToPage()` fires a debounced progress save timer but calls `NavigateTo()` immediately. If user rapidly flips pages, the previous page's progress may never be saved.
  - File: `MangaReaderV3Web/Pages/MangaReader.razor:977-995`

- [x] **[Frontend] DotNetObjectReference leak on Webtoon mode toggle**
      `HandleWebtoonModeChange` creates a new `_objRef` via `??=` operator but never disposes the existing reference if one was already set. Multiple toggles accumulate orphaned JS-to-C# references.
  - File: `MangaReaderV3Web/Pages/MangaReader.razor:1034, 1089`

### Low

- [x] **[Routing] `scan/{directoryPath}` route should use catch-all for file paths**
      Changed to `scan/{**directoryPath}` catch-all route to handle path separators correctly.
  - File: Controllers/MangaDirectoryWatcherController.cs:114

- [x] **[Dead Code] RepairThumbnails JobType defined but unused**
      Not dead code — used by `MaintenanceController.RepairThumbnails` endpoint and frontend UI. Marked as resolved.
  - File: `Data/JobTypes.cs:18`

- [x] **[Consistency] Inconsistent FirstOrDefault vs SingleOrDefault usage**
      Changed 37 `FirstOrDefaultAsync` calls to `SingleOrDefaultAsync` across 7 repositories where queries target unique constraints (PK, composite unique). Kept `FirstOrDefault` for non-unique columns (FileHash, OrderBy queries).
  - Files: Multiple repositories

- [x] **[Performance] PendingJobService.MarkStaleJobsAsync loads all stale jobs into memory**
      Replaced load-all-then-save with `ExecuteUpdateAsync` for bulk UPDATE directly in DB.
  - File: `Services/PendingJobService.cs:238-253`

- [x] **[Caching] Thumbnail 304 logic requires both validators**
      Conditional GET handling returns `304` only when both `If-Modified-Since` and `If-None-Match` match; clients sending only one validator miss cache hits and redownload thumbnails unnecessarily.
  - File: `Controllers/MangaController.cs`

- [x] **[Search] Parser docs and behavior disagree for underscore handling**
      Fixed docs to match actual behavior — underscores are treated as literal characters, not separators.
  - File: `Services/Search/SearchQueryParser.cs`

- [x] **[Content-Type] Page endpoint always serves image/jpeg**
      `GetPage` returns `image/jpeg` for every page stream even when the source page is PNG/WebP, causing incorrect content-type responses.
  - File: `Controllers/MangaController.cs`

- [x] **[Security] Missing HTTP security headers in nginx gateway**
      No `X-Content-Type-Options`, `X-Frame-Options`, `Strict-Transport-Security`, or `X-XSS-Protection` headers configured.
  - File: `gateway/nginx.conf`

- [x] **[Config] JWT ClockSkew set to zero — no tolerance for server clock drift**
      Changed from `TimeSpan.Zero` to `TimeSpan.FromSeconds(30)` for reasonable clock drift tolerance.
  - File: `Program.cs:553`

- [x] **[Config] docker-compose.yml hardcoded external manga volume path**
      The optional second-library mount was machine-specific. Now uses `${EXTERNAL_MANGA_HOST_PATH}` environment variable.
  - File: `docker-compose.yml:132`

- [ ] **[Queue/Scan] Prioritize newly modified manga during large scans**
      During initial scans/DB rebuilds, enqueue newer files first so recently added manga become readable sooner. Prefer best-effort ordering (e.g., LastWriteTimeUtc desc + optional fast-lane interleaving) without forcing strict single-thread processing.
  - Suggested config: `Scan.PrioritizeRecentFiles`, `Scan.RecentWindowDays`, `Scan.RecentInterleaveRatio`
  - Files: `Data/Messaging/Consumers/ScanDirectoryConsumer.cs`, `Services/MangaFileScanner.cs`, `Services/SystemConfigSeederService.cs`

- [x] **[Resource Leak] Temp thumbnail files not cleaned on failure**
      `SaveThumbnailAsync()` creates directories but if subsequent save fails, partial/corrupt thumbnail files remain. No cleanup mechanism for failed thumbnail saves.
  - File: `Services/FileProcessingService.cs:330-348`

- [x] **[Search] Unclosed quotes in search query not handled**
      If user provides `tag:"unclosed value`, the `inQuotes` flag remains true at end of parsing. Final token includes the trailing quote literal, producing unexpected results instead of a clear error.
  - File: `Services/Search/SearchQueryParser.cs:140-186`

- [x] **[Performance] Cache compression wastes CPU on already-compressed images**
      Removed GZip compression from `AddBytesToCacheAsync` — raw byte data is typically already-compressed images.
  - File: `Services/CacheService.cs:359-373`

- [x] **[Observability] Console.log and Console.WriteLine left in production code**
      Debug logging statements scattered across reader.js and multiple Blazor pages. Pollutes browser DevTools and logs.
  - Files: `MangaReaderV3Web/wwwroot/js/reader.js`, `MangaReaderV3Web/Pages/MangaReader.razor`

- [x] **[Observability] JobHistory.JobId correlation field populated but never queryable**
      Added `JobId` to the `SearchText` filter in `GetJobHistoryPagedAsync` so it's searchable via the history search endpoint.
  - Files: `Services/JobHistoryService.cs:130-137`

---

## Major Features (Planned)

### Tag Voting & Power User System

- **Status**: Planning
- **Document**: [docs/features/tag-voting-system.md](docs/features/tag-voting-system.md)
- **Summary**: Community-driven tag moderation with user power levels, voting, and configurable thresholds
- **Key Features**:
  - User power system (0-100+ levels, unlocks capabilities)
  - Tag voting (+1/-1) with vote weight by power level
  - User-submitted tags with approval workflow
  - Configurable visibility thresholds (global, per-category, per-tag)
  - Tag aliases/deduplication (schoolgirl = school girl)
  - Mod can hide API tags without deleting
  - Review queue and cleanup tools for mods

  - Notification system for tag events

### Plugin-Based Metadata Provider System

- **Status**: Planning
- **Document**: [docs/features/plugin-metadata-provider-system.md](docs/features/plugin-metadata-provider-system.md)
- **Summary**: Pluggable multi-source metadata provider architecture with queue integration, provider ordering, throttling, and future external plugin loading.
- **Key Features**:
  - Provider contract + orchestrator for multiple external sources
  - Per-provider enable/disable, timeout, and rate-limit config
  - Queue pipeline integration for metadata processing jobs
  - Metadata merge/scoring with source provenance
  - Future support for external plugin assembly loading

### Admin Configuration Dashboard

- **Status**: Complete
- **Summary**: Runtime system configuration via admin dashboard. DB-backed `SystemConfig` table + singleton cache service + REST API + Blazor admin page with per-category tabs, validation, audit history, and restart-required badges.

#### What was implemented

- [x] **SystemConfig & SystemConfigAudit DB tables** with EF Core migration
- [x] **SystemConfigService** (singleton, ConcurrentDictionary cache, JSON validation rules)
- [x] **SystemConfigSeederService** (startup seeder for 24 config entries across 7 categories)
- [x] **SystemConfigController** (Admin-only CRUD + batch update + reset to default + audit history)
- [x] **SystemConfiguration.razor** admin page with MudTabs per category, appropriate input controls, save/reset per category
- [x] **SystemConfigAuditDialog.razor** for viewing change history per setting
- [x] **Settings across categories**: Cache, FileProcessing, Hangfire, Performance, Queue, Security
- [x] **All services wired up**: MangaApiMetadataService, MangaRepository, CacheService, FileProcessingService, ScanDirectoryConsumer, MangaFileScanner, PerformanceMetricsService, Program.cs
- [x] **RequiresRestart badges** on MassTransit/Hangfire settings
- [x] **Job history enrichment**: Failed jobs correctly marked as "Failed", all consumers report manga title + outcome details
- [x] **Full test coverage**: Backend unit tests, bUnit tests, 7 E2E Playwright tests (194/194 passing)

---

## Sorting & Discovery Enhancements

### Additional Sort Options

- **Existing**: Rating (high/low), Most viewed, Newest, Title A-Z, Last viewed, File modified
- **Missing**: Least viewed (`viewcount_asc`) - simple addition to frontend dropdown

### Hot/Trending/Popular Sort

- **Problem**: "Most viewed" shows all-time popular, not currently trending
- **Goal**: Sort by recent popularity/engagement velocity
- **Possible Metrics**:
  - Views per time period (views in last 7 days, 30 days)
  - View velocity (views/day recently vs historically)
  - Recent interaction score (views + favorites + ratings in last X days)
  - Weighted decay (recent views count more than old views)
- **Implementation Approach**:
  1. Track view timestamps (new `MangaViewLog` table with UserId?, MangaId, ViewedAt)
  2. Create `TrendingScore` calculated field or materialized view
  3. Scheduled job to recalculate trending scores (hourly/daily)
  4. Add "Trending" / "Hot" sort option to frontend
- **Algorithm Example**:

  ```
  trending_score = (views_last_7_days * 3) + (views_last_30_days * 1) + (favorites_last_7_days * 5)
  ```

  Or use exponential decay: `score = SUM(1 / (1 + days_since_view)^decay_factor)`

- **Considerations**:
  - Anonymous vs authenticated view tracking
  - Privacy: store aggregate counts vs individual view logs
  - Performance: pre-calculate scores vs calculate on-demand

---

## Performance Improvements

### Runtime Performance (Completed)

- [x] **Increase Cache Size** - Bump `MangaTransferService` from 20 to 150 items
- [x] **Skeleton Loaders** - Replace loading spinners with skeleton cards for perceived performance
- [x] **Persist Library Cache** - Store recent search results in localStorage
- [x] **Service Worker / PWA** - Cache static assets, enable "install as app"
- [x] **Redis Page Caching** - Cache page images in Redis with compression
- [x] **Archive Pooling** - Pool MemoryMappedFile handles for concurrent access
- [x] **Thumbnail Pre-generation** - Pre-generate first N page thumbnails on import

### Initial Load Performance

These optimizations target the 10-15 second cold start when opening the app in a new tab.

| Priority | Item                             | Impact  | Effort | Status  |
| -------- | -------------------------------- | ------- | ------ | ------- |
| 1        | **Brotli Compression**           | -1-2s   | Low    | ✅ Done |
| 2        | **HTTP/2 Preload Hints**         | -0.5s   | Low    | ✅ Done |
| 3        | **Invariant Globalization**      | -2-3MB  | Low    | ✅ Done |
| 4        | **Lazy Load Assemblies**         | -2-4s   | High   | On Hold |
| 5        | **Aggressive Assembly Trimming** | -1-2s   | Low    | Pending |
| 6        | **Optimize Startup Code**        | -0.5-1s | Medium | Pending |

**Completed (Session 2026-02-01):**

- **Brotli Compression**: Switched to `fholzer/nginx-brotli` image, enabled `brotli_static on` in nginx.conf
- **HTTP/2 Preload Hints**: Added `<link rel="preload">` for blazor.webassembly.js, blazor.boot.json, MudBlazor CSS/JS
- **DNS Prefetch/Preconnect**: Added for Google Fonts
- **Invariant Globalization**: Removed ICU data files (~2-3MB) - app is English-only

**On Hold:**

- **Lazy Load Assemblies**: Requires creating separate Razor Class Library for admin pages. Current architecture compiles all pages into single assembly. Medium-high effort for ~2-4s improvement.

**Pending:**

- **Aggressive Assembly Trimming**: Enable `TrimMode=link` for more aggressive dead code removal. Needs testing for reflection-based code.
- **Optimize Startup Code**: Defer non-critical service registrations, lazy-initialize services not needed immediately.

### Image & Rendering Optimizations (Can Do Now)

These apply to the current Blazor WASM frontend and the existing API. Benefits carry over to all future frontends.

**Backend — Image Serving:**

- [ ] **Responsive thumbnail sizes** — serve different sizes based on context. Currently all thumbnails are 600px max. Add a `?size=small` (200px for grid), `?size=medium` (400px for detail), `?size=full` (600px for reader). Reduces bandwidth on MangaList grid significantly.
- [ ] **Blur-up placeholders** — generate a tiny ~20px blurred thumbnail alongside the normal thumbnail during import. Encode as base64 and include in manga DTO. Frontend shows it instantly while real image loads (much better perceived performance than skeleton/spinner).
- [ ] **Stale-while-revalidate HTTP headers** — add `Cache-Control: public, max-age=300, stale-while-revalidate=3600` to thumbnail and page image responses. Browser cache serves instantly and refreshes in background. Free performance boost, no frontend changes needed.
- [ ] **HTTP/3 support** — nginx supports it now. ~10-15% faster for image-heavy pages due to better multiplexing. Config change only (`listen 443 quic`).

**Frontend — CSS/Rendering:**

- [ ] **`content-visibility: auto` on manga cards** — CSS property that tells the browser to skip rendering off-screen cards. Huge win for large grids. Just add `content-visibility: auto; contain-intrinsic-size: 300px 400px;` to card CSS.
- [ ] **Reader page prefetch depth** — currently prefetches next/prev 1 page. Consider making the prefetch depth configurable (e.g., next 3 pages) especially on fast connections. Could tie into the Admin Config Dashboard.

**Already Done (for reference):**

- [x] `loading="lazy"` on grid thumbnails (`MangaList.razor:219`)
- [x] Prefetch manga details on hover (`MangaList.razor:213`)
- [x] Reader prefetches next/prev pages (hidden img buffer, `MangaReader.razor:174`)
- [x] Thumbnails already WebP at 80-85 quality (`FileProcessingService.cs`)
- [x] Brotli compression for static assets

---

### Blazor Web App Migration Considerations

Things to leverage when building Frontend #2 (Blazor Web App). These are features of the Blazor Web App platform, not something to implement on current WASM.

- **Streaming rendering** — `[StreamRendering]` attribute on components. Page shell renders instantly, data streams in as queries complete. No loading spinners needed. Built into .NET 9.
- **Partial prerendering** — static parts (nav, layout, footer) render on server instantly as plain HTML. Only interactive parts (search, reader) hydrate after WASM loads.
- **Enhanced navigation** — Blazor Web App intercepts link clicks and does SPA-style navigation with server rendering. Pages feel instant without full reloads, no client-side router needed.
- **View Transitions API** — native browser API for smooth page transitions. Manga card → detail page can have a shared element animation. Add `<meta name="view-transition" content="same-origin">` and CSS `view-transition-name` properties.
- **Speculation Rules API** — tell the browser to pre-render pages the user is likely to visit. Add `<script type="speculationrules">` with URL patterns. Browser pre-renders in background before user clicks.

### HTMX Frontend Considerations

Things to leverage when building Frontend #3 (Razor Pages + HTMX). These are HTMX-specific features.

- **`hx-preload` extension** — preloads page content on hover/mousedown. By the time user clicks, HTML is already fetched. One-line addition.
- **View Transitions + HTMX** — one config line: `<meta name="htmx-config" content='{"globalViewTransitions":true}'>`. Smooth cross-page transitions for free.
- **`hx-trigger="revealed"`** — infinite scroll without any JS. Automatically loads more manga cards as user scrolls down.
- **SSE for real-time** — replace SignalR with Server-Sent Events (`EventSource`). Simpler, lighter, works natively with HTMX via `sse` extension.

---

### Frontend #2: Blazor Web App (Server + WASM Hybrid)

- **Status**: In Progress (core app working, admin pages not yet migrated)
- **Priority**: High — fixes the 10-15s cold start while keeping all existing code
- **Project**: `MangaReaderV3Web.BlazorApp/` (server host) + `MangaReaderV3Web.BlazorApp.Client/` (WASM components)
- **Port**: `:3102` (existing WASM stays on `:3101`)
- **Documentation**: [docs/blazor-web-app.md](docs/blazor-web-app.md)

**What this is:**

- Same `.razor` components, same MudBlazor, same C# — just hosted differently
- Server pre-renders HTML on first request (instant display)
- WASM downloads in background, takes over interactivity when ready
- Best of both worlds: instant load + full client-side interactivity

**What changes from current WASM setup:**

- New project type: Blazor Web App (not standalone WASM)
- Render modes per page/component: `@rendermode InteractiveWebAssembly` or `InteractiveAuto`
- Server project hosts the app (not static nginx)
- Auth: can use cookie auth for pre-rendering, then JWT for WASM mode
- SignalR works natively in server mode (no extra setup)

**Implementation Phases:**

Phase 1 — Project Setup:

- [x] Create `MangaReaderV3Web.BlazorApp` using `dotnet new blazor` template
- [x] Add `.Client` project for WASM components (Blazor Web App pattern)
- [x] Add to docker-compose on `:3102`
- [x] Configure CORS for new origin
- [x] Set up MudBlazor in new project

Phase 2 — Migrate Components:

- [x] Copy existing `.razor` pages and components (most should work as-is)
- [x] Add `@rendermode` directives — `InteractiveAuto` for pages, `InteractiveWebAssembly` for heavy components
- [x] Migrate service registrations (DI setup)
- [x] Migrate NSwag generated client + HttpClient configuration
- [x] Migrate JwtHandler / auth flow (adapt for server pre-rendering)

Phase 3 — Adapt for Dual Render Mode:

- [x] Handle services that use `IJSRuntime` / `localStorage` (not available during server pre-render)
- [x] Add `OperatingSystem.IsBrowser()` guards where needed
- [ ] Test all pages in both server-rendered and WASM modes
- [x] Ensure MudBlazor dialogs/snackbars work in both modes

Phase 4 — Polish & Deploy:

- [x] Update gateway nginx config to route to new frontend at `/new/`
- [x] URL-preserving site switcher (path + query params preserved when switching)
- [x] Site switcher button in manga reader top bar
- [ ] Performance comparison: measure initial load vs current WASM
- [x] Add E2E tests for site switching (SiteSwitcherE2ETests — 12 tests)
- [x] Keep existing WASM frontend as fallback on `:3101`

Phase 5 — Remaining Work:

- [ ] Migrate admin pages (Dashboard, Cache, Queues, Backup, Maintenance, etc.)
- [ ] Add admin nav section to new app MainLayout
- [ ] Migrate PerformanceDashboard page

**Key Considerations:**

- MudBlazor fully supports Blazor Web App — no CSS framework change needed
- Most `.razor` files copy directly, main work is auth + JS interop guards
- Server pre-rendering means first paint in <1s instead of 10-15s
- WASM still handles all interactivity after hydration

---

### Frontend #3: Razor Pages + HTMX (Experimental)

- **Status**: Phases 1-3 Complete (list, detail, reader, auth, favorites, progress, search suggestions, chapter nav)
- **Priority**: Low — experimental alternative, different tech stack entirely
- **Tests**: 248 unit/integration tests (`MangaReaderV3Web.Htmx.Tests/`) + E2E tests
- **Project**: `MangaReaderV3Web.Htmx/` (new Razor Pages project)
- **Port**: `:3103` (alongside WASM on `:3101` and Blazor Web App on `:3102`)

**What this is:**

- Completely different from Blazor — plain server-rendered HTML with HTMX for interactivity
- No WASM, no Blazor components, no MudBlazor
- Server renders HTML fragments, HTMX swaps them into the page
- Near-instant page loads, ~14KB JS total

**Architecture:**

```
Browser ←→ HTMX (swap HTML fragments)
              ↕
         Razor Pages (server-side .cshtml, renders HTML)
              ↕
         MangaReaderV3 API (existing, unchanged)
```

**Why try this:**

- Learning exercise — HTMX is a very different paradigm
- Extremely fast — no framework overhead at all
- Good for comparison: Blazor WASM vs Blazor Web App vs HTMX
- Could become the primary frontend if it feels better to use

**Implementation Phases:**

Phase 1 — Scaffolding:

- [x] Create `MangaReaderV3Web.Htmx` Razor Pages project
- [x] Add to docker-compose on `:3103`
- [x] Configure CORS for new origin
- [x] Set up layout + CSS framework (DaisyUI/Tailwind)
- [x] Cookie-based auth middleware (server exchanges JWT with API, browser gets cookie)
- [x] HttpClient service to call existing API

Phase 2 — Core Pages:

- [x] MangaList — grid view with HTMX search (`hx-get`, `hx-trigger="keyup changed delay:300ms"`)
- [x] MangaDetail — metadata page
- [x] MangaReader — page viewer with HTMX navigation and reader settings
- [x] Login/Register — form pages
- [x] Favorites page

Phase 3 — Advanced Features:

- [x] Search suggestions — `hx-get` with debounce, dropdown swap
- [x] Reading progress — resume tracking, progress page
- [x] Chapter navigation — prev/next chapter links
- [x] Hover popover — `hx-get` triggered on `mouseenter`, swap popover content
- [x] Infinite scroll or pagination — `hx-get` with `hx-trigger="revealed"`

Phase 4 — Admin Dashboard:

- [ ] Dashboard — system health, directory management
- [ ] User management — table with inline actions via `hx-post`/`hx-delete`
- [ ] Maintenance — health checks, orphan cleanup
- [ ] Configuration dashboard — settings from Admin Config Dashboard feature
- [ ] Backup management — with SSE or polling for progress (replaces SignalR)

**Key Decisions:**

- **CSS Framework**: Leaning **DaisyUI + Tailwind** — 50+ pre-built components (cards, modals, drawers, tabs, etc.) needed for manga grid, reader, admin dashboards. Pico CSS too limited for this use case.
- **Auth**: Cookie-based (Razor Pages handles JWT exchange with API, browser gets session cookie)
- **Real-time updates**: SSE (`EventSource`) or HTMX polling (`hx-trigger="every 2s"`) — replaces SignalR
- **Image loading**: `loading="lazy"`, HTMX preload extension for reader pages

---

### Multi-Frontend Infrastructure

Shared setup needed for all three frontends to coexist:

- [x] Update CORS config to allow `:3101`, `:3102`, `:3103` origins
- [x] Update docker-compose with services for each frontend
- [x] Update gateway nginx to route: `/` → `:3101`, `/new/` → `:3102`, `/htmx/` → `:3103`
- [x] Shared API — no backend changes needed (all frontends call same REST API)
- [x] Document how to run each frontend in dev mode (see `docs/htmx-frontend.md`, `docs/blazor-web-app.md`)

---

## Media & Format Support

- [ ] **Video Thumbnail Generation** - archives containing only videos (MP4, WebM) currently skip thumbnail generation. Implement frame extraction (e.g., via FFmpeg/Xabe.FFmpeg) to create a static WebP or animated WebM thumbnail for video content.
- [x] **GIF Thumbnail Support** - natively support GIF archives by extracting the first frame as the thumbnail (SkiaSharp).

---

## UI/UX Improvements

- [x] **Tags on Manga Cards** - Show some tags below thumbnail in manga list
- [x] **Hover Info Popover** - Show detailed manga info (tags, artist, pages, etc.) on hover
- [ ] **More Themes** - Additional color schemes beyond dark/light
- [ ] **Keyboard Shortcuts** - Global navigation (J/K next/prev, / for search, etc.)
- [ ] **Reader Thumbnail Filmstrip Navigation** - In `MangaReader`, when the bottom controls/slider are shown, also show a horizontal strip of page thumbnails with the current page highlighted. Clicking a thumbnail should jump directly to that page, and the strip should stay synced as the current page changes.

---

## Organization & Discovery

- [ ] **Smart Collections** - Auto-generated collections by artist, language, tag
- [ ] **Reading Lists/Playlists** - Custom lists beyond favorites
- [ ] **Category Exclusion Filter** - Allow hiding/excluding one or more categories from the manga list (inverse of filtering by category). Users should be able to toggle categories off so manga in those categories don't appear in results.
- [ ] **Tag Blacklist** - Hide manga with certain tags globally
- [ ] **Duplicate Detection** - Find potential duplicate files by hash similarity
- [ ] **Custom Sort Presets** - Save favorite sort configurations

---

## Bulk Operations

- [ ] **Multi-select Mode** - Select multiple manga for bulk edit/delete/favorite
- [ ] **Batch Metadata Fetch** - Fetch metadata for multiple selected manga at once

---

## Import/Export

- [ ] **Export Library** - Backup favorites, progress, ratings as JSON
- [ ] **Import Metadata** - Import from external provider URLs (AniList, MangaDex, etc.)

---

## Reader Input & Navigation

- [x] **Scroll-to-next-page toggle with boundary threshold** - Add a reader option to enable/disable wheel-based page turn. When enabled, large pages should scroll normally first; only trigger next/previous page after reaching top/bottom boundary and crossing a configurable threshold (e.g., 3 extra wheel ticks).
- [ ] **Custom input mapping (keyboard + mouse buttons)** - Let users remap reader actions (next/prev page, up/down, etc.) to custom keys and mouse buttons, with UI for binding and conflict handling.

---

## Completed

- [x] Purge operations (danger zone) in maintenance page
- [x] Registration error handling fix
- [x] Quick reading direction toggle in reader
- [x] Orphan detection optimization (parallel file checks)
- [x] Initial load performance: Brotli compression, preload hints, invariant globalization
- [x] Memory leak fix: DotNetObjectReference in MangaReader webtoon mode
- [x] Memory leak fix: Timer disposal guards in MangaList
- [x] Security: Remove DatabaseDebugController (SQL injection vulnerability)
- [x] Security: Fix path traversal in backup download endpoint
- [x] Security: Add authorization to backup download endpoint
- [x] Security: Fix unauthenticated rating endpoints (tie to JWT claims)
- [x] Security: Enforce production credentials (throw if DB/RabbitMQ passwords missing)
- [x] Performance: Fix N+1 queries in search suggestions (group join instead of correlated subqueries)
- [x] Performance: Add AsNoTracking to read-only queries (FavoriteRepository, ReadingProgressRepository)
- [x] Performance: Add composite index on UserReadingSessions (UserId, MangaId, EndedAt)
- [x] Reliability: MassTransit retry policies with transient/permanent failure distinction
- [x] Reliability: Fix silent failure in PendingJobService.RemovePendingJobAsync
- [x] Reliability: Add stale job detection to PendingJobService
- [x] Code quality: Extract CacheService GetRawCacheDataAsync helper
- [x] Code quality: Fix GZipStream + RecyclableMemoryStream interaction (leaveOpen: true)
- [x] Code quality: Remove sync-over-async methods in MangaApiMetadataService
- [x] Fix: Reduce excessive logging and stop unauthorized API polling
- [x] Fix: Add Manga Directory dialog double-click issue (disable button during async, proper state management)
- [x] Fix: Browser back button navigating through reader pages (use `replace: true` in NavigateTo)
- [x] Fix: Prefixed search partial match (quoted values now trigger exact match via `IsExact` flag)
- [x] Fix: Clickable tag/artist names with special characters (wrap in quotes: `tag:"big breasts"`)
- [x] Fix: Auth state not clearing on token expiration (JwtHandler now calls `ClearCacheAndNotify`)
- [x] Search: Add missing `author:` and `event:` namespace support to query builder/parser
- [x] Search: Add `character` negation filter support
- [x] Fix: Sort direction not working (frontend cache key missing `_descending`)
- [x] Fix: API memory growth (RecyclableMemoryStreamManager unlimited pool, page caching during thumbnail pre-gen, ArchivePool thread-unsafe ref counting)
- [x] Fix: ArchivePool race condition on concurrent MMF creation
- [x] Performance: Batch archive opens in PreGeneratePageThumbnailsAsync (1 open vs 10 per manga)
- [x] Performance: Add Server GC + heap limit for Docker container
- [x] Docker: Switch API to Alpine base image (291MB -> 200MB)
- [x] Docker: Remove unused packages (AutoMapper, ApplicationInsights, SqlClient, System.Drawing.Common, MiniProfiler)
- [x] Docker: Remove dead MappingProfile.cs and AutoMapper registration
- [x] Docker: Move pgadmin/redisinsight to `profiles: ["tools"]`
- [x] Admin Configuration Dashboard: DB-backed runtime config (24 settings, 7 categories, audit trail, restart badges)
- [x] Job history enrichment: Failed jobs correctly marked as "Failed" with manga title + outcome details
- [x] Job history observer: Context extraction for thumbnail, metadata, scan, and file processing jobs
- [x] Blazor Web App: Project setup, component migration, gateway routing at `/new/`
- [x] Blazor Web App: URL-preserving site switcher between classic and new app
- [x] Blazor Web App: Site switcher button in manga reader top bar
- [x] Blazor Web App: Shared auth (localStorage JWT tokens work across both apps via same origin)
- [x] Blazor Web App: E2E tests for site switching, routing, and shared auth
- [x] Reader parity: wheel-page-turn toggle/threshold across Classic + Blazor Web + HTMX
- [x] HTMX MangaList: page size + thumbnail size + grid margin settings (with settings modal + URL persistence)
- [x] E2E safety hardening: isolated-only guard (`E2E_ISOLATED=true`) + localhost blocking by default

---

Last updated: 2026-02-18

---

## Feature Planning Documents

| Feature                        | Document                                                   | Status   |
| ------------------------------ | ---------------------------------------------------------- | -------- |
| Tag Voting & Power User System | [tag-voting-system.md](docs/features/tag-voting-system.md) | Planning |
| Plugin-Based Metadata Provider System | [plugin-metadata-provider-system.md](docs/features/plugin-metadata-provider-system.md) | Planning |
