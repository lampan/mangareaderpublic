using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Test.Helpers;
using Test.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Test.Performance
{
    /// <summary>
    /// Detailed profiling tests to identify performance bottlenecks in file processing.
    /// </summary>
    [Trait("Category", "Performance")]
    public class FileProcessingProfilingTests : IntegrationTestBase
    {
        private readonly ITestOutputHelper _output;

        public FileProcessingProfilingTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
            _output = output;
        }

        /// <summary>
        /// Profiles each step of the file processing pipeline to identify bottlenecks.
        /// </summary>
        [Fact]
        public async Task ProfileFileProcessingPipeline()
        {
            // Get the required services
            using var scope = Factory!.Services.CreateScope();
            var fileScanner = scope.ServiceProvider.GetRequiredService<IMangaFileScanner>();
            var fileProcessingService = scope.ServiceProvider.GetRequiredService<IFileProcessingService>();
            var archiveService = scope.ServiceProvider.GetRequiredService<IArchiveService>();
            var metadataReader = scope.ServiceProvider.GetRequiredService<IMangaMetadataReader>();

            // Create a temporary directory for test files
            var tempDir = Path.Combine(Path.GetTempPath(), $"profiling_test_{Guid.NewGuid()}");
            Directory.CreateDirectory(tempDir);

            try
            {
                // Create a test manga file with a larger image for realistic processing
                var filePath = CreateTestMangaFileWithRealImage(tempDir);
                var stopwatch = new Stopwatch();
                var timings = new Dictionary<string, long>();

                Output.WriteLine($"\n===== FILE PROCESSING PIPELINE PROFILING =====");
                Output.WriteLine($"Test file: {filePath}");
                Output.WriteLine($"File size: {new FileInfo(filePath).Length} bytes\n");

                // 1. Profile file hash calculation
                stopwatch.Restart();
                var fileHash = await fileProcessingService.CalculateFileHashAsync(filePath);
                stopwatch.Stop();
                timings["1. CalculateFileHash"] = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"1. CalculateFileHash: {stopwatch.ElapsedMilliseconds}ms");

                // 2. Profile page count (opens archive)
                stopwatch.Restart();
                var pageCount = archiveService.GetTotalPages(filePath);
                stopwatch.Stop();
                timings["2. GetTotalPages"] = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"2. GetTotalPages: {stopwatch.ElapsedMilliseconds}ms (pages: {pageCount})");

                // 3. Profile metadata extraction (opens archive again)
                stopwatch.Restart();
                var metadataEntryPath = archiveService.FindMetadataFile(filePath);
                stopwatch.Stop();
                timings["3. FindMetadataFile"] = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"3. FindMetadataFile: {stopwatch.ElapsedMilliseconds}ms (found: {metadataEntryPath ?? "none"})");

                // 4. Profile thumbnail creation (opens archive again + image processing)
                stopwatch.Restart();
                var thumbnail = await fileProcessingService.CreateThumbnailAsync(filePath);
                stopwatch.Stop();
                timings["4. CreateThumbnail"] = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"4. CreateThumbnail: {stopwatch.ElapsedMilliseconds}ms");

                // 5. Profile the full ProcessMangaFileAsync for comparison
                // Clear any previous data first
                await DatabaseHelper.ClearAllData(scope.ServiceProvider.GetRequiredService<MangaReaderAPI.Data.Context.AppDbContext>());

                // Create a fresh test file
                var filePath2 = CreateTestMangaFileWithRealImage(tempDir, "test_manga_full.cbz");

                stopwatch.Restart();
                var result = await fileScanner.ProcessMangaFileAsync(filePath2);
                stopwatch.Stop();
                timings["5. Full ProcessMangaFileAsync"] = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"5. Full ProcessMangaFileAsync: {stopwatch.ElapsedMilliseconds}ms");

                // Summary
                Output.WriteLine($"\n===== PROFILING SUMMARY =====");
                long componentSum = timings["1. CalculateFileHash"] +
                                   timings["2. GetTotalPages"] +
                                   timings["3. FindMetadataFile"] +
                                   timings["4. CreateThumbnail"];
                Output.WriteLine($"Sum of components: {componentSum}ms");
                Output.WriteLine($"Full pipeline: {timings["5. Full ProcessMangaFileAsync"]}ms");
                Output.WriteLine($"Overhead (DB ops, lookups): {timings["5. Full ProcessMangaFileAsync"] - componentSum}ms");
                Output.WriteLine($"===============================\n");

                // Assert that file processing completes in reasonable time
                Assert.True(timings["5. Full ProcessMangaFileAsync"] < 2000,
                    $"Full pipeline ({timings["5. Full ProcessMangaFileAsync"]}ms) exceeded 2000ms threshold");
            }
            finally
            {
                // Clean up
                if (Directory.Exists(tempDir))
                {
                    try { Directory.Delete(tempDir, true); }
                    catch { /* Ignore cleanup errors */ }
                }
            }
        }

        /// <summary>
        /// Creates a test manga file with a more realistic (larger) image for profiling.
        /// </summary>
        private string CreateTestMangaFileWithRealImage(string directory, string? fileName = null)
        {
            fileName ??= $"test_manga_{Guid.NewGuid()}.cbz";
            var filePath = Path.Combine(directory, fileName);

            // Create a valid ZIP archive with a 100x100 PNG (more realistic than 1x1)
            using (var zipStream = new FileStream(filePath, FileMode.Create))
            using (var archive = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Create))
            {
                // Add multiple pages
                for (int i = 1; i <= 5; i++)
                {
                    var entry = archive.CreateEntry($"page_{i:D3}.png");
                    using var entryStream = entry.Open();
                    // Create a small but valid PNG (100x100 white image)
                    var pngData = CreateSimplePng(100, 100);
                    entryStream.Write(pngData, 0, pngData.Length);
                }
            }

            return filePath;
        }

        /// <summary>
        /// Creates a simple uncompressed PNG of the specified size.
        /// </summary>
        private byte[] CreateSimplePng(int width, int height)
        {
            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);

            // PNG Signature
            writer.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });

            // IHDR chunk
            var ihdr = new byte[] {
                (byte)(width >> 24), (byte)(width >> 16), (byte)(width >> 8), (byte)width,
                (byte)(height >> 24), (byte)(height >> 16), (byte)(height >> 8), (byte)height,
                8, 2, 0, 0, 0 // 8-bit RGB, no compression, no filter, no interlace
            };
            WritePngChunk(writer, "IHDR", ihdr);

            // IDAT chunk (raw image data - all white pixels)
            // For a simple approach, we'll create minimal valid IDAT
            var rawData = new List<byte>();
            for (int y = 0; y < height; y++)
            {
                rawData.Add(0); // Filter type: None
                for (int x = 0; x < width; x++)
                {
                    rawData.Add(255); // R
                    rawData.Add(255); // G
                    rawData.Add(255); // B
                }
            }

            // Compress with zlib
            var compressedData = CompressZlib(rawData.ToArray());
            WritePngChunk(writer, "IDAT", compressedData);

            // IEND chunk
            WritePngChunk(writer, "IEND", Array.Empty<byte>());

            return ms.ToArray();
        }

        private void WritePngChunk(BinaryWriter writer, string type, byte[] data)
        {
            // Length (big-endian)
            var length = data.Length;
            writer.Write(new byte[] { (byte)(length >> 24), (byte)(length >> 16), (byte)(length >> 8), (byte)length });

            // Type
            var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
            writer.Write(typeBytes);

            // Data
            writer.Write(data);

            // CRC32 (over type + data)
            var crcData = new byte[typeBytes.Length + data.Length];
            Buffer.BlockCopy(typeBytes, 0, crcData, 0, typeBytes.Length);
            Buffer.BlockCopy(data, 0, crcData, typeBytes.Length, data.Length);
            var crc = CalculateCrc32(crcData);
            writer.Write(new byte[] { (byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc });
        }

        private byte[] CompressZlib(byte[] data)
        {
            using var outputStream = new MemoryStream();
            // Zlib header
            outputStream.WriteByte(0x78); // CMF
            outputStream.WriteByte(0x9C); // FLG

            using (var deflateStream = new System.IO.Compression.DeflateStream(outputStream, System.IO.Compression.CompressionLevel.Fastest, true))
            {
                deflateStream.Write(data, 0, data.Length);
            }

            // Adler-32 checksum
            var adler = CalculateAdler32(data);
            outputStream.Write(new byte[] { (byte)(adler >> 24), (byte)(adler >> 16), (byte)(adler >> 8), (byte)adler }, 0, 4);

            return outputStream.ToArray();
        }

        private uint CalculateAdler32(byte[] data)
        {
            uint a = 1, b = 0;
            foreach (var byteVal in data)
            {
                a = (a + byteVal) % 65521;
                b = (b + a) % 65521;
            }
            return (b << 16) | a;
        }

        private uint CalculateCrc32(byte[] data)
        {
            uint crc = 0xFFFFFFFF;
            foreach (var byteVal in data)
            {
                crc ^= byteVal;
                for (int i = 0; i < 8; i++)
                {
                    crc = (crc >> 1) ^ (0xEDB88320 & ~((crc & 1) - 1));
                }
            }
            return ~crc;
        }
    }
}