# Caching Architecture & Performance Optimization

This document provides a detailed technical overview of the multi-layered caching solution implemented in MangaReaderV3. Our architecture is designed for high performance, low latency, and offline capability.

## Overview: The 5-Layer Strategy

MangaReaderV3 employs five distinct layers of caching to ensure a premium user experience:

1. **Browser Cache (Service Worker)**: Stale-While-Revalidate caching for images and static assets.
2. **API Repository Cache**: Fine-grained caching of DTOs and metadata.
3. **Distributed Cache (Redis)**: High-performance, compressed storage for shared API state.
4. **In-Memory Fallback**: Localized memory cache for transient data or testing.
5. **Disk Cache**: Persistent storage for generated thumbnails and processed pages.

---

## 🏗️ Layer 1: Frontend & Service Worker (PWA)

Located in: `MangaReaderV3Web/wwwroot/service-worker.published.js`

The frontend uses a **Stale-While-Revalidate** strategy for manga pages and thumbnails.

- **Mechanism**: When an image is requested, the Service Worker immediately serves the cached version (if available) while simultaneously fetching the latest version from the network to update the cache.
- **Scope**: Covers all images under `/api/Manga/.../thumbnail` and `/api/Manga/.../page/`.
- **Offline Support**: Static assets (.dll, .wasm, .css, etc.) are cached during installation for full PWA functionality.

---

## ⚡ Layer 2 & 3: API Cache Service & Redis

Located in: `MangaReaderV3API/Services/CacheService.cs`

The `CacheService` is a sophisticated wrapper around `IDistributedCache` with several advanced features:

### Smart Compression

- **Automatic**: Data larger than **1KB** is automatically compressed using **GZip (CompressionLevel.Fastest)**.
- **Transparency**: Keys for compressed data are prefixed with `compressed:` for internal tracking.

### Optimized Serialization

- Uses `JsonSerializer` with customized options for performance:
  - `ReferenceHandler.Preserve` for complex entity relationships.
  - `DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull` to reduce payload size.
  - Custom Converters for specialized DTO types (e.g., `MangaDtoConverter`).

### Invalidation Logic

- **Pattern Invalidation**: Supports clearing keys by prefix (e.g., `InvalidateCachePatternAsync("manga:id:")`).
- **Cache Pruning**: Self-manages size by removing excess items (default limit: 1000 items) to prevent memory bloat.

---

## 📂 Layer 4: Repository-Level Caching

Located in: `MangaReaderV3API/Data/Repositories/MangaRepository.cs`

The repository layer defines specific Time-To-Live (TTL) values for different types of data:

| Constant | Duration | Usage |
| :--- | :--- | :--- |
| `ShortCacheTTL` | 1 Minute | Highly volatile search results |
| `DefaultCacheTTL` | 5 Minutes | Individual Manga DTOs, Tag lists |
| `LongCacheTTL` | 1 Hour | Bulk lists (All Manga), Category hierarchies |

**Key Key Patterns:**

- `manga:id:{id}`: Basic metadata.
- `manga:id:details:{id}`: Full metadata including relationships.
- `manga:category:name:{name}`: Category-filtered results.

---

## 🖼️ Layer 5: disk-Based Thumbnail Cache

Located in: `MangaReaderV3API/Services/MangaPageService.cs`

To avoid expensive archive extraction and resizing on every request:

- **Storage**: Thumbnails are stored as high-efficiency **WebP** files on disk.
- **Path**: Configurable via `MangaPageService:TempPageDirectory` (defaults to OS temp).
- **Check**: The service always checks for the `.webp` file on disk before starting an extraction/resize process using `SkiaSharp`.

---

## 📊 Monitoring & Metrics

All cache operations are tracked via the `PerformanceMetricsService`.

- **Tracked Metrics**: `Cache_Hits`, `Cache_Misses`, `Cache_Serialization_Errors`, and operation timings like `Cache_Add_{Type}`.
- **Reporting**: Metrics are logged periodically and can be exposed via API for visualization.

## 🛠️ Configuration

Redis is configured in `Program.cs` and can be pointed to any instance via the connection string:

```json
"ConnectionStrings": {
  "Redis": "localhost:6379,allowAdmin=true"
}
```

If Redis is unavailable, the system transparently falls back to `AddDistributedMemoryCache()`.
