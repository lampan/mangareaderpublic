using System.Reflection;
using Bunit;
using MangaReaderV3Web.Pages.Admin.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using MudBlazor;
using MudBlazor.Services;
using System.Net;
using System.Net.Http;
using Xunit;

namespace MangaReaderV3Web.UnitTests.Pages.Admin.Dialogs
{
    /// <summary>
    /// Note: MudDialog content does not render via direct bUnit rendering — it only renders when
    /// shown through IDialogService. UI-level verification lives in E2E (UserManagementE2ETests).
    /// These tests cover instantiation, parameter wiring, and the SubmitAsync logic via reflection.
    /// </summary>
    public class CreateUserDialogTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<ISnackbar> _snackbar = new();
        private readonly Mock<IMudDialogInstance> _dialog = new();
        private readonly Mock<HttpMessageHandler> _http = new();
        private readonly List<HttpRequestMessage> _capturedRequests = new();

        public CreateUserDialogTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_snackbar.Object);

            _http.Protected()
                .Setup<Task<HttpResponseMessage>>("SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .Callback<HttpRequestMessage, CancellationToken>(async (req, _) =>
                {
                    // Buffer body so it can be read after handler returns
                    if (req.Content is not null)
                        await req.Content.LoadIntoBufferAsync();
                    _capturedRequests.Add(req);
                })
                .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"id\":\"new-id\",\"username\":\"newuser\",\"email\":\"new@x.com\",\"roles\":[\"User\"]}")
                });

            var client = new HttpClient(_http.Object) { BaseAddress = new Uri("http://localhost/") };
            _ctx.Services.AddSingleton(client);
        }

        private IRenderedComponent<CreateUserDialog> RenderDialog()
        {
            _ctx.Render<MudPopoverProvider>();
            return _ctx.Render<CreateUserDialog>(p => p
                .Add(d => d.AvailableRoles, new List<string> { "Admin", "User", "Editor" })
                .AddCascadingValue(_dialog.Object));
        }

        private static void SetField<T>(CreateUserDialog instance, string name, T value)
        {
            var field = typeof(CreateUserDialog).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(field);
            field!.SetValue(instance, value);
        }

        private static T? GetField<T>(CreateUserDialog instance, string name)
        {
            var field = typeof(CreateUserDialog).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(field);
            return (T?)field!.GetValue(instance);
        }

        private static Task InvokeSubmitAsync(CreateUserDialog instance)
        {
            var method = typeof(CreateUserDialog).GetMethod("SubmitAsync", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(method);
            return (Task)method!.Invoke(instance, null)!;
        }

        [Fact]
        public void Dialog_CanBeInstantiated()
        {
            var cut = RenderDialog();
            Assert.NotNull(cut);
        }

        [Fact]
        public void AvailableRoles_AreSetFromParameter()
        {
            var cut = RenderDialog();
            Assert.Equal(new[] { "Admin", "User", "Editor" }, cut.Instance.AvailableRoles);
        }

        [Fact]
        public void DefaultRole_FallsBackToFirstAvailable_WhenUserNotInList()
        {
            // Simulate older deployment where "User" role might be absent
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<CreateUserDialog>(p => p
                .Add(d => d.AvailableRoles, new List<string> { "Admin", "Editor" })
                .AddCascadingValue(_dialog.Object));

            Assert.Equal("Admin", GetField<string>(cut.Instance, "_role"));
        }

        [Fact]
        public async Task Submit_PostsToCorrectEndpoint_WithExpectedBody()
        {
            var cut = RenderDialog();
            SetField(cut.Instance, "_username", "newuser");
            SetField(cut.Instance, "_email", "new@x.com");
            SetField(cut.Instance, "_password", "StrongPass123!");
            SetField(cut.Instance, "_role", "User");
            SetField(cut.Instance, "_isValid", true);

            await cut.InvokeAsync(() => InvokeSubmitAsync(cut.Instance));

            Assert.Single(_capturedRequests);
            var req = _capturedRequests[0];
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.EndsWith("api/admin/users", req.RequestUri!.AbsolutePath);

            var body = await req.Content!.ReadAsStringAsync();
            Assert.Contains("\"username\":\"newuser\"", body);
            Assert.Contains("\"email\":\"new@x.com\"", body);
            Assert.Contains("\"password\":\"StrongPass123!\"", body);
            Assert.Contains("\"role\":\"User\"", body);
        }

        [Fact]
        public async Task Submit_ClosesDialogWithSuccess_OnApiOk()
        {
            var cut = RenderDialog();
            SetField(cut.Instance, "_username", "newuser");
            SetField(cut.Instance, "_email", "new@x.com");
            SetField(cut.Instance, "_password", "StrongPass123!");
            SetField(cut.Instance, "_role", "User");
            SetField(cut.Instance, "_isValid", true);

            await cut.InvokeAsync(() => InvokeSubmitAsync(cut.Instance));

            _dialog.Verify(d => d.Close(It.Is<DialogResult>(r => !r.Canceled)), Times.Once);
        }

        [Fact]
        public async Task Submit_PopulatesErrorMessage_OnApiFailure()
        {
            _http.Reset();
            _http.Protected()
                .Setup<Task<HttpResponseMessage>>("SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("{\"statusCode\":400,\"message\":\"Username already exists\"}")
                });

            var cut = RenderDialog();
            SetField(cut.Instance, "_username", "existing");
            SetField(cut.Instance, "_email", "e@x.com");
            SetField(cut.Instance, "_password", "StrongPass123!");
            SetField(cut.Instance, "_role", "User");
            SetField(cut.Instance, "_isValid", true);

            await cut.InvokeAsync(() => InvokeSubmitAsync(cut.Instance));

            var error = GetField<string>(cut.Instance, "_errorMessage");
            Assert.Equal("Username already exists", error);
            _dialog.Verify(d => d.Close(It.IsAny<DialogResult>()), Times.Never);
        }

        [Fact]
        public async Task Submit_AggregatesValidationErrors_FromErrorList()
        {
            _http.Reset();
            _http.Protected()
                .Setup<Task<HttpResponseMessage>>("SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("{\"statusCode\":400,\"message\":\"Validation failed\",\"errors\":[\"Password too short\",\"Password requires digit\"]}")
                });

            var cut = RenderDialog();
            SetField(cut.Instance, "_username", "u");
            SetField(cut.Instance, "_email", "u@x.com");
            SetField(cut.Instance, "_password", "weak");
            SetField(cut.Instance, "_role", "User");
            SetField(cut.Instance, "_isValid", true);

            await cut.InvokeAsync(() => InvokeSubmitAsync(cut.Instance));

            var error = GetField<string>(cut.Instance, "_errorMessage");
            Assert.Contains("Password too short", error);
            Assert.Contains("Password requires digit", error);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
