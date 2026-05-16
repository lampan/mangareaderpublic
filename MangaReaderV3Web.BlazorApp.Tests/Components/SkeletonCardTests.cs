using System.Globalization;
using Bunit;
using MangaReaderV3Web.BlazorApp.Client.Components;
using MudBlazor.Services;
using Xunit;

namespace MangaReaderV3Web.BlazorApp.Tests.Components
{
    public class SkeletonCardTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();

        public SkeletonCardTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
            _ctx.Services.AddMudServices();
        }

        [Fact]
        public void SkeletonCard_Renders_WithDefaultAspectRatio()
        {
            // Act
            var cut = _ctx.Render<SkeletonCard>();

            // Assert
            var cardElement = cut.Find(".skeleton-card");
            Assert.NotNull(cardElement);

            var style = cardElement.GetAttribute("style");
            Assert.Contains("aspect-ratio: 1 / 1.333", style);
        }

        [Fact]
        public void SkeletonCard_Renders_WithCustomAspectRatio()
        {
            // Act
            var cut = _ctx.Render<SkeletonCard>(parameters =>
                parameters.Add(p => p.AspectRatio, 1.5));

            // Assert
            var cardElement = cut.Find(".skeleton-card");
            var style = cardElement.GetAttribute("style");
            Assert.Contains("aspect-ratio: 1 / 1.5", style);
        }

        [Fact]
        public void SkeletonCard_ShowsTags_ByDefault()
        {
            // Act
            var cut = _ctx.Render<SkeletonCard>();

            // Assert
            var tagsContainer = cut.FindAll(".skeleton-tags-container");
            Assert.Single(tagsContainer);
        }

        [Fact]
        public void SkeletonCard_HidesTags_WhenShowTagsFalse()
        {
            // Act
            var cut = _ctx.Render<SkeletonCard>(parameters =>
                parameters.Add(p => p.ShowTags, false));

            // Assert
            var tagsContainer = cut.FindAll(".skeleton-tags-container");
            Assert.Empty(tagsContainer);
        }

        [Fact]
        public void SkeletonCard_HasMangaCardWrapper()
        {
            // Act
            var cut = _ctx.Render<SkeletonCard>();

            // Assert - should have wrapper class for grid alignment
            var wrapper = cut.Find(".manga-card-wrapper");
            Assert.NotNull(wrapper);
        }

        [Fact]
        public void SkeletonCard_HasOverlayBottom()
        {
            // Act
            var cut = _ctx.Render<SkeletonCard>();

            // Assert - should have bottom overlay with skeleton text
            var overlay = cut.Find(".skeleton-overlay-bottom");
            Assert.NotNull(overlay);
        }

        [Fact]
        public void SkeletonCard_HasImageContainer()
        {
            // Act
            var cut = _ctx.Render<SkeletonCard>();

            // Assert - should have image container
            var container = cut.Find(".skeleton-image-container");
            Assert.NotNull(container);
        }

        [Theory]
        [InlineData(1.0)]
        [InlineData(1.333)]
        [InlineData(1.5)]
        [InlineData(1.8)]
        public void SkeletonCard_SupportsVariousAspectRatios(double ratio)
        {
            // Act
            var cut = _ctx.Render<SkeletonCard>(parameters =>
                parameters.Add(p => p.AspectRatio, ratio));

            // Assert
            var cardElement = cut.Find(".skeleton-card");
            var style = cardElement.GetAttribute("style");
            // Use InvariantCulture because the component formats with invariant culture
            Assert.Contains($"aspect-ratio: 1 / {ratio.ToString(CultureInfo.InvariantCulture)}", style);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
