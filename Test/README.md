# Test Directory

This directory contains test projects for the MangaReaderV3 application.

## Test Projects

- **Test/**: Backend unit and integration tests for the API (xUnit + Testcontainers)
- **MangaReaderV3Web.UnitTests/**: Frontend #1 (Blazor WASM) bUnit tests
- **MangaReaderV3Web.BlazorApp.Tests/**: Frontend #2 (Blazor Web App) bUnit tests
- **MangaReaderV3Web.Htmx.Tests/**: Frontend #3 (HTMX) unit + integration tests (WebApplicationFactory + AngleSharp)
- **MangaReaderV3.E2ETests/**: Playwright E2E tests (requires Docker via `run-e2e.ps1`)

## Test Categories

The test suite includes various categories of tests:

- **Unit Tests**: Tests for individual components in isolation
- **Integration Tests**: Tests for components working together
- **Controller Tests**: Tests for API controllers
- **Repository Tests**: Tests for data access layer
- **Service Tests**: Tests for business logic services

## Database Testing

Tests use a combination of:

- In-memory database for unit tests
- Docker-based PostgreSQL instances for integration tests using Testcontainers
- Mock repositories for isolated testing

## Running Tests

To run all tests:

```bash
dotnet test
```

To run backend tests using the recommended script:

```bash
powershell -ExecutionPolicy Bypass -File "Test/run-tests.ps1"
```

To run a specific category of tests:

```bash
dotnet test --filter "Category=UnitTest"
```

## E2E Safety (Important)

Recent E2E changes enforce isolation so tests do not write to your live/local app database by mistake.

- `MangaReaderV3.E2ETests/Fixtures/PlaywrightFixture.cs` now requires:
  - `BASE_URL`
  - `GATEWAY_URL`
  - `API_BASE_URL`
  - `E2E_ISOLATED=true`
- Localhost/loopback E2E URLs are blocked by default.
- `docker-compose.e2e.yml` is configured with isolated service hosts and `E2E_ISOLATED=true`.
- Escape hatch (intentional only): `E2E_ALLOW_NON_ISOLATED=true`.

Recommended run path:

```powershell
.\run-e2e.ps1
```

This uses the dedicated E2E docker compose stack and avoids cross-contaminating local/live data.

## App-Specific E2E Filters

Use `run-e2e.ps1 -Filter` to target specific frontend suites:

```powershell
# HTMX-only E2E
.\run-e2e.ps1 -Filter "FullyQualifiedName~HtmxMangaListE2ETests|FullyQualifiedName~HtmxReaderE2ETests|FullyQualifiedName~HtmxVersionSwitchE2ETests"

# Blazor Web App reader E2E
.\run-e2e.ps1 -Filter "FullyQualifiedName~NewAppReaderE2ETests|FullyQualifiedName~SiteSwitcherE2ETests"

# Classic Blazor WASM reader E2E
.\run-e2e.ps1 -Filter "FullyQualifiedName~ReaderTests"
```

## Test Coverage

Test coverage reports can be generated using:

```bash
dotnet test /p:CollectCoverage=true /p:CoverletOutputFormat=cobertura
```

## Continuous Integration

CI/CD pipelines are not currently configured in this repository.

## Writing Tests

When adding new features, please follow these guidelines:

- Write unit tests for all new functionality
- Ensure tests are isolated and don't depend on external resources
- Mock external dependencies
- Follow the existing test naming conventions
- Use appropriate test categories

## Test Utilities

The test projects include utility classes for:

- Creating test data
- Setting up test environments
- Mocking dependencies
- Asserting expected outcomes

# MangaReader Test Project

This project contains tests for the MangaReader application.

## Running Tests

### Using the provided scripts

We provide scripts to run tests with minimal output:

```bash
# Run all tests with minimal output
./run-tests.ps1

# Run specific tests with minimal output
./run-tests.ps1 -Filter "FullyQualifiedName=Test.Services.TestCacheServiceTests.InvalidateCachePatternAsync_ShouldRemoveMatchingMangaKeys"

# Run tests with even less output but still showing errors
./run-tests.ps1 -Quiet
./run-tests.ps1 -Filter "FullyQualifiedName=Test.Services.TestCacheServiceTests" -Quiet
```

For Windows users, you can use the batch file:

```cmd
run-tests.bat
run-tests.bat "FullyQualifiedName=Test.Services.TestCacheServiceTests"
run-tests.bat --quiet
```

### Error Reporting

Even in quiet mode, the test runner will show:

- Which tests failed
- Error messages from failed tests
- Test summary statistics

This ensures you always have the information needed to diagnose test failures.

### Using dotnet test directly

```bash
# Run all tests
dotnet test

# Run specific tests
dotnet test --filter "FullyQualifiedName=Test.Services.TestCacheServiceTests"

# Run tests with minimal output
dotnet test --settings test.runsettings --verbosity minimal
```

## Test Categories

The test suite is organized into categories using xUnit Traits. This allows you to run specific groups of tests or exclude slow-running tests.

| Category | Description |
|----------|-------------|
| `Unit` | Fast, isolated tests that do not require external dependencies (DB, FileSystem). |
| `Integration` | Tests that verify interaction between components, often using a real (containerized) database. |
| `Services` | Tests specifically targeting the Service layer logic. |
| `Repository` | Tests for the Data Access Layer (Repositories). |
| `Controller` | Integration tests for API endpoints. |
| `Performance` | Benchmarks and stress tests. |
| `Stress` | Long-running tests for high-load scenarios. |
| `E2E` | End-to-End Playwright tests for full UI workflows. |

## Test Suite Size

- **Backend tests**: 767+ (unit + integration + service + repository + controller)
- **E2E tests**: 194 (Playwright, full Docker stack)
- **Frontend #1 unit tests**: 195 bUnit tests in `MangaReaderV3Web.UnitTests`
- **Frontend #2 unit tests**: ~150 bUnit tests in `MangaReaderV3Web.BlazorApp.Tests`
- **Frontend #3 tests**: 248 unit + integration tests in `MangaReaderV3Web.Htmx.Tests`
- **Total**: 1,550+

## New Test Files (Jan-Feb 2026)

### E2E Tests (Playwright)
- `ChapterNavigationE2ETests.cs` - Reader chapter navigation buttons
- `ChapterLinkingE2ETests.cs` - Chapter group dialog workflow
- `ReadingProgressE2ETests.cs` - Progress page functionality
- `MangaCardBadgeE2ETests.cs` - Card badges and navigation
- `MaintenanceE2ETests.cs` - Admin maintenance dashboard (health checks, orphan cleanup, category repair)
- `SystemConfigurationE2ETests.cs` - Admin configuration dashboard (categories, update, reset, audit, restart badges)

### Integration Tests
- `ReadingProgressControllerIntegrationTests.cs` - Reading progress API
- `ChapterGroupControllerIntegrationTests.cs` - Chapter group API
- `MangaSourceControllerIntegrationTests.cs` - Metadata source API
- `MaintenanceControllerIntegrationTests.cs` - Maintenance API endpoints (admin only)

### Repository Tests
- `ReadingProgressRepositoryTests.cs` - User reading progress CRUD
- `ChapterGroupRepositoryTests.cs` - Chapter group and linking
- `MangaSourceRepositoryTests.cs` - Metadata source tracking
- `MaintenanceRepositoryTests.cs` - Orphan detection, category repair, thumbnail health

### Frontend Unit Tests (bUnit)
- `MaintenanceOperationsTests.cs` - Maintenance page rendering, null safety, disposal
- `SystemConfigurationTests.cs` - System configuration page rendering, category tabs, save/reset

### Service Tests (Feb 2026 - System Config)
- `SystemConfigServiceTests.cs` - Config service CRUD, validation, caching, batch update

### Updated Tests (Feb 2026 - Security Session)
- `MangaRatingIntegrationTests.cs` - Updated for authenticated rating endpoints (JWT claims)
- `CacheServiceTests.cs` - Fixed RecyclableMemoryStreamManager constructor
- `MangaPageServiceTests.cs` - Fixed RecyclableMemoryStreamManager constructor
- `DatabaseDebugControllerIntegrationTests.cs` - **DELETED** (controller removed for security)

## Advanced Test Running

### Running Specific Categories

To run only tests in a specific category (e.g., Services):

```bash
dotnet test --filter "Category=Services"
```

To run multiple categories (OR logic):

```bash
dotnet test --filter "Category=Services|Category=Unit"
```

### Excluding Tests

To exclude slow-running tests or specific categories (e.g., exclude Performance and E2E):

```bash
dotnet test --filter "Category!=Performance&Category!=E2E"
```

**Note:** The `&` operator ensures that *both* conditions must be true (i.e., it is NOT Performance AND it is NOT E2E).

### Combining Filters

You can combine filters to be very specific. For example, run Integration tests but exclude those in the "Slow" category (if defined):

```bash
dotnet test --filter "Category=Integration&Category!=Slow"
```

### Using the Test Runner Script

Our `run-tests.ps1` script supports passing raw filters directly:

```powershell
./run-tests.ps1 -Filter "Category=Services"
```

To exclude E2E tests using the script:

```powershell
./run-tests.ps1 -Filter "Category!=E2E"
```

## Test Configuration

The test configuration is defined in `test.runsettings`. This file configures:

- Test output verbosity
- Logging levels
- Test timeout
- Test results directory

## Reducing Database Output

By default, the tests are configured to minimize database-related output. If you need to see database operations for debugging, you can modify the logging levels in:

1. `test.runsettings`
2. `appsettings.Test.json`
3. `TestLoggingHelper.cs`

## Test Data

Test data is generated using:

- In-memory databases
- Docker containers for PostgreSQL (via Testcontainers)
- Bogus for generating fake data

## Shared Test Data Generation

To ensure consistent test data across all tests, we use a shared approach to data generation:

1. The `IntegrationTestBase` class includes a `TestDataGenerator` property that provides access to a `MangaTestDataGenerator` instance
2. By default, the `SeedDatabase` method in `IntegrationTestBase` calls `TestDataGenerator.SeedBasicTestData`
3. Test classes can override `SeedDatabase` to use custom seeding logic if needed

### Available Seeding Methods

The `MangaTestDataGenerator` class provides several methods for seeding test data:

- `SeedBasicTestData`: Seeds a standard set of test data with 3 manga, 5 tags, 3 authors, and 2 series
- `SeedCustomTestData`: Seeds a customizable amount of test data with parameters for the number of entities
- `SeedPerformanceTestData`: Seeds a large amount of test data for performance testing (up to hundreds of manga)

### Example Usage

```csharp
// Use the default basic test data
protected override void SeedDatabase(AppDbContext dbContext)
{
    // This is the default implementation in IntegrationTestBase
    TestDataGenerator.SeedBasicTestData(dbContext);
}

// Use custom test data
protected override void SeedDatabase(AppDbContext dbContext)
{
    // Create 10 manga with 8 tags, 5 authors, and 3 series
    TestDataGenerator.SeedCustomTestData(dbContext, 10, 8, 5, 3);
}

// Use performance test data
protected override void SeedDatabase(AppDbContext dbContext)
{
    // Create 100 manga with related entities for performance testing
    TestDataGenerator.SeedPerformanceTestData(dbContext, 100);
}
```

## Optimized Test Performance

### Shared PostgreSQL Container

To improve test performance, we now use a shared PostgreSQL container across test classes instead of creating a new container for each test class. This is implemented using xUnit's Collection Fixtures.

The shared container is defined in `PostgreSqlContainerFixture.cs` and is used by all integration tests. The container is started once at the beginning of the test run and stopped at the end, which significantly reduces the time needed to run the tests.

Each test class cleans the database before running its tests, rather than recreating the container. This is done using the `CleanDatabaseAsync` method in the `PostgreSqlContainerFixture` class, which truncates all tables in the database.

### How to Use the Shared Container

To use the shared container in your integration tests:

1. Make sure your test class inherits from `IntegrationTestBase`
2. Add the `[Collection("PostgreSqlContainer")]` attribute to your test class
3. Update the constructor to accept a `PostgreSqlContainerFixture` parameter and pass it to the base constructor

Example:

```csharp
[Collection("PostgreSqlContainer")]
public class MyIntegrationTests : IntegrationTestBase
{
    public MyIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture) 
        : base(output, containerFixture)
    {
        // Your initialization code
    }
    
    // Your test methods
}
```
