namespace MangaReaderV3Web.BlazorApp.Client.Models
{
    public class UserDisplaySettings
    {
        public int ItemsPerPage { get; set; } = 24;
        public int CardWidth { get; set; } = 180;
        public double CardAspectRatio { get; set; } = 1.333; // Height / Width (4/3)
        public int GridMaxWidth { get; set; } = 100; // Percentage of container
        public bool WebtoonMode { get; set; }
        public bool WakeLockEnabled { get; set; }

        public bool FullscreenMode { get; set; }
        public ReadingDirection Direction { get; set; } = ReadingDirection.LeftToRight;
        public ReaderLayoutMode Layout { get; set; } = ReaderLayoutMode.Single;
        public ProgressBarPosition ProgressPosition { get; set; } = ProgressBarPosition.Bottom;
        public bool InvertClickZones { get; set; }
        public string ReaderBackgroundColor { get; set; } = "Theme"; // "Theme", "White", "Black"
        public int MaxWidthPixels { get; set; } // 0 for unlimited
        public int? CustomImageWidth { get; set; } // Custom width in pixels, overrides fit
        public int? CustomImageHeight { get; set; } // Custom height in pixels, overrides fit
        public bool DoubleClickFullscreen { get; set; } = true;
        public bool ShowHeaderWhenMenuPinned { get; set; } = true;
        public bool ShowPageNumberWhenProgressHidden { get; set; } = true;
        public bool GreyscalePages { get; set; }
        public bool DimPages { get; set; }
        public int StripMargin { get; set; } = 4;
        public bool AutoAdvanceChapter { get; set; }
        public int AutoScrollOffset { get; set; }
        public bool EnableWheelPageTurn { get; set; } = true;
        public int WheelPageTurnThreshold { get; set; } = 3;

        // Image Fit Toggle (persisted)
        public bool FitToWidth { get; set; } = true;
        public bool FitToHeight { get; set; } = true;
        public bool StretchSmallPages { get; set; }

        // Title font size on manga cards (rem)
        public double TitleFontSize { get; set; } = 0.9;

        // Category Sort Preference (MangaList page)
        public string CategorySortBy { get; set; } = "name_asc";

        // Helper to get Aspect Ratio as string for CSS
        public string GetAspectRatioCss() => CardAspectRatio.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
    }
}
