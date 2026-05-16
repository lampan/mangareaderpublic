using System.Collections.Concurrent;

namespace MangaReaderAPI.Services.Interfaces;

public interface IScanStateService
{
    /// <summary>
    /// Attempts to start a scan for the given directory.
    /// Returns true if the scan can proceed (no other scan active for this directory).
    /// Returns false if a scan is already in progress.
    /// </summary>
    bool TryStartScan(string directoryPath);

    /// <summary>
    /// Marks the scan for the given directory as finished.
    /// </summary>
    void FinishScan(string directoryPath);

    /// <summary>
    /// Checks if a scan is currently in progress for the directory.
    /// </summary>
    bool IsScanning(string directoryPath);
}

public class ScanStateService : IScanStateService
{
    private readonly ConcurrentDictionary<string, byte> _activeScans = new();
    private readonly ILogger<ScanStateService> _logger;

    public ScanStateService(ILogger<ScanStateService> logger)
    {
        _logger = logger;
    }

    public bool TryStartScan(string directoryPath)
    {
        // Normalize logic could reside here or caller. 
        // Assuming caller provides consistent paths or we do simple strict matching.
        // For robustness, we could normalize, but for now strict string match.

        if (_activeScans.TryAdd(directoryPath, 0))
        {
            _logger.LogDebug("Scan lock acquired for: {Path}", directoryPath);
            return true;
        }

        _logger.LogDebug("Scan lock denied for: {Path} (Already scanning)", directoryPath);
        return false;
    }

    public void FinishScan(string directoryPath)
    {
        if (_activeScans.TryRemove(directoryPath, out _))
        {
            _logger.LogDebug("Scan lock released for: {Path}", directoryPath);
        }
        else
        {
            _logger.LogWarning("Attempted to release scan lock for {Path} but it was not held.", directoryPath);
        }
    }

    public bool IsScanning(string directoryPath)
    {
        return _activeScans.ContainsKey(directoryPath);
    }
}
