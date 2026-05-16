namespace MangaReaderV3Web.BlazorApp.Client.Models
{
    public enum ReaderLayoutMode
    {
        Single,
        Double,
        LongStrip, // Webtoon
        WideStrip
    }

    public enum ReadingDirection
    {
        LeftToRight,
        RightToLeft
    }

    public enum ProgressBarPosition
    {
        Bottom,
        Left,
        Right,
        None
    }
}
