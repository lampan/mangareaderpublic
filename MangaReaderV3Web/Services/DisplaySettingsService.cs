using System.Text.Json;
using MangaReaderV3Web.Models;
using Microsoft.JSInterop;

namespace MangaReaderV3Web.Services
{
    public interface IDisplaySettingsService
    {
        Task<UserDisplaySettings> GetSettingsAsync();
        Task SaveSettingsAsync(UserDisplaySettings settings);
        event Action OnSettingsChanged;
    }

    public class DisplaySettingsService : IDisplaySettingsService
    {
        private readonly IJSRuntime _jsRuntime;
        private const string StorageKey = "manga_display_settings";
        private UserDisplaySettings? _cachedSettings;

        public event Action? OnSettingsChanged;

        public DisplaySettingsService(IJSRuntime jsRuntime)
        {
            _jsRuntime = jsRuntime;
        }

        public async Task<UserDisplaySettings> GetSettingsAsync()
        {
            if (_cachedSettings != null)
                return _cachedSettings;

            try
            {
                var json = await _jsRuntime.InvokeAsync<string>("localStorage.getItem", StorageKey);
                if (string.IsNullOrEmpty(json))
                {
                    _cachedSettings = new UserDisplaySettings();
                }
                else
                {
                    _cachedSettings = JsonSerializer.Deserialize<UserDisplaySettings>(json) ?? new UserDisplaySettings();
                }
            }
            catch
            {
                _cachedSettings = new UserDisplaySettings();
            }

            return _cachedSettings;
        }

        public async Task SaveSettingsAsync(UserDisplaySettings settings)
        {
            _cachedSettings = settings;
            var json = JsonSerializer.Serialize(settings);
            await _jsRuntime.InvokeVoidAsync("localStorage.setItem", StorageKey, json);
            OnSettingsChanged?.Invoke();
        }
    }
}
