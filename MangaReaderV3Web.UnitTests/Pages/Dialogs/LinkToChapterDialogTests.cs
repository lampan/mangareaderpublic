using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.Pages.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Xunit;

namespace MangaReaderV3Web.UnitTests.Pages.Dialogs
{
    /// <summary>
    /// Note: MudDialog components don't render their DialogContent/DialogActions properly in bUnit
    /// when rendered directly. The dialog content is only rendered when shown through IDialogService.
    /// These behaviors are tested via E2E tests (ChapterLinkingE2ETests).
    ///
    /// This test class verifies that the component can be instantiated without errors.
    /// </summary>
    public class LinkToChapterDialogTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IChapterGroupClient> _mockChapterGroupClient;
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<IMudDialogInstance> _mockDialogInstance;

        public LinkToChapterDialogTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockChapterGroupClient = new Mock<IChapterGroupClient>();
            _mockSnackbar = new Mock<ISnackbar>();
            _mockDialogInstance = new Mock<IMudDialogInstance>();

            // Setup default mock responses for both overloads
            _mockChapterGroupClient.Setup(c => c.GetAllGroupsAsync())
                .ReturnsAsync(new List<MangaChapterGroupDTO>());
            _mockChapterGroupClient.Setup(c => c.GetAllGroupsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<MangaChapterGroupDTO>());

            // Services
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockChapterGroupClient.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
        }

        [Fact]
        public void LinkToChapterDialog_CanBeInstantiated()
        {
            // Act - render the component
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<LinkToChapterDialog>(parameters => parameters
                .Add(p => p.MangaId, 1)
                .Add(p => p.MangaTitle, "Test Manga")
                .AddCascadingValue(_mockDialogInstance.Object));

            // Assert - component renders without throwing
            Assert.NotNull(cut);
        }

        [Fact]
        public void LinkToChapterDialog_CallsGetAllGroupsOnInit()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<LinkToChapterDialog>(parameters => parameters
                .Add(p => p.MangaId, 1)
                .Add(p => p.MangaTitle, "Test Manga")
                .AddCascadingValue(_mockDialogInstance.Object));

            // Assert - verify API was called
            _mockChapterGroupClient.Verify(c => c.GetAllGroupsAsync(), Times.AtLeastOnce);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
