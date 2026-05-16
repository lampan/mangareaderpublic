# MangaReaderV3Web

The frontend web application for MangaReaderV3, built with Blazor WebAssembly.

## Directory Structure

- **Pages/**: Blazor pages and components
- **Layout/**: Main layout and navigation components
- **Services/**: Frontend-specific business logic and API clients
- **Identity/**: JWT authentication handling and state management
- **wwwroot/**: Static assets (CSS, JS, images)

## Features

### Core Features
- **Manga Library**: Browse, search, and read manga with a premium UI
- **Admin Edit Mode**: Admins can edit manga metadata inline (title, description, tags, authors, artists, series, groups, characters, parodies)
- **Real-time Feedback**: SignalR integration for progress tracking of long-running tasks
- **Authentication**: JWT-based secure access with role-based authorization
- **Responsive Design**: Mobile-friendly interface powered by MudBlazor
- **Reader Wheel Paging**: Toggleable wheel-based page turn with configurable boundary threshold

### Reading Progress
- **Progress Page** (`/progress`): View all manga you've started reading with progress bars
- **Automatic Progress Tracking**: Your reading position is saved automatically
- **Completion Badges**: Visual indicators on manga cards for completed/unread status
- **Continue Reading**: One-click resume from where you left off

### Chapter Linking
- **Chapter Groups**: Group related manga together as a series
- **Link Dialog**: Easy-to-use dialog for linking manga to chapter groups
- **Chapter Navigation**: Prev/Next chapter buttons in the reader when manga is linked
- **Chapter Management**: Admin page for managing all chapter groups

### Library Enhancements
- **Card Badges**: Green checkmark for completed, "NEW" badge for unread manga
- **Category Sorting**: Sort categories by name, date created, or last modified
- **Server-side Category Search**: Efficient handling of large category collections
- **Metadata Selection**: Search and apply metadata from registered external providers (`IMetadataProvider`) with fuzzy matching

### Admin Features
- **User Management** (`/admin/users`): Manage users, roles, lock/unlock accounts, soft-delete
- **Queue Management** (`/admin/queue`): Monitor pending jobs, view history with enriched details, retry failed jobs
- **Backup Management** (`/admin/backup`): Create and restore database backups with real-time progress
- **System Configuration** (`/admin/configuration`): Runtime configuration dashboard
  - Settings grouped by category (Cache, FileProcessing, Hangfire, Performance, Queue, Security) with per-category tabs
  - "Requires Restart" badges, reset to default, audit history per setting
- **Maintenance Dashboard** (`/admin/maintenance`): System health monitoring and repair
  - Health check scans for missing files, corrupt archives, orphaned records
  - Orphan cleanup removes DB entries for deleted files
  - Category repair fixes timestamps, broken parent references, empty categories
  - Thumbnail repair queues regeneration for missing thumbnails
  - Real-time progress updates via SignalR

## Application Setup

The application is initialized in `Program.cs` using a custom JWT-based authentication provider:

```csharp
builder.Services.AddAuthorizationCore();
builder.Services.AddScoped<JwtAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());
```

## API Communication

The web application communicates with the MangaReaderV3API backend using generated clients:

- **MangaClient**: Library management
- **AuthClient**: User authentication
- **JobHistoryClient**: Background task tracking
- **QueueManagementClient**: RabbitMQ/MassTransit monitoring
- **MaintenanceClient**: System health and repair operations
- **UserManagementClient**: Admin user management
- **SystemConfigClient**: Runtime system configuration
- **ReadingProgressClient**: Reading progress tracking
- **ChapterGroupClient**: Chapter linking and navigation

The API base URL is configured in `wwwroot/appsettings.json`.

## Development

### Prerequisites

- .NET 9.0 SDK

### Running Locally

```bash
dotnet run
```

By default, the application is available at the URL specified in `launchSettings.json` (typically `https://localhost:7101` or similar).

### Docker

The web application is served via Nginx in Docker. In the default Docker Compose configuration, it is accessible via the Gateway on port **8081**.

### Configuration

Frontend settings are located in `MangaReaderV3Web/wwwroot/appsettings.json`:

```json
{
  "ApiBaseUrl": "http://localhost:5002/"
}
```
