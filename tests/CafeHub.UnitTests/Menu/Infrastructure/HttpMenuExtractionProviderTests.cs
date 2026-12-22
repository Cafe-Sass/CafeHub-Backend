using System.Net;
using System.Text;
using CafeHub.Application.Menu;
using CafeHub.Infrastructure.Menu;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Menu.Infrastructure
{
    public sealed class HttpMenuExtractionProviderTests
    {
        private const string MediaKey = "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/0123456789abcdef0123456789abcdef";

        private const string OkJson = """
            {
              "request_id": "req-1",
              "menu": {
                "categories": [
                  {
                    "name_ar": "مشروبات ساخنة",
                    "name_en": "Hot Drinks",
                    "price_columns": [],
                    "items": [
                      {
                        "name_ar": "لاتيه",
                        "name_en": "Latte",
                        "price": null,
                        "variants": { "عادي": 45, "جامبو": 79 },
                        "confidence": 0.9,
                        "flags": [],
                        "issues": [],
                        "needs_review": false
                      },
                      {
                        "name_ar": null,
                        "name_en": "Water",
                        "price": 10,
                        "variants": {},
                        "confidence": 0.8,
                        "flags": [],
                        "issues": [],
                        "needs_review": false
                      }
                    ]
                  }
                ]
              },
              "issues": [],
              "reliability": "ok",
              "truncated": false,
              "tiles": 1,
              "stats": { "items": 2, "needs_review": 0, "blocking": 0 },
              "model": "test-model",
              "ms": 10
            }
            """;

        private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];
        private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
        private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4 test");

        private readonly StubMediaStorage storage = new() { Content = Jpeg };
        private readonly StubHandler handler = new();

        [Fact]
        public async Task Success_MapsTheResponseToExtractionRows()
        {
            var result = await Provider().ExtractAsync(MediaKey, default);

            Assert.True(result.IsSuccess);
            Assert.Equal(3, result.Value.Items.Count);

            var first = result.Value.Items[0];
            Assert.Equal("مشروبات ساخنة", first.CategoryName);
            Assert.Equal("لاتيه", first.ProductName);
            Assert.Equal("عادي", first.SizeName);
            Assert.Equal(45m, first.Price);

            Assert.Equal("جامبو", result.Value.Items[1].SizeName);
            Assert.Equal(79m, result.Value.Items[1].Price);

            var water = result.Value.Items[2];
            Assert.Equal("Water", water.ProductName);
            Assert.Equal("Regular", water.SizeName);
            Assert.Equal(10m, water.Price);
        }

        [Fact]
        public async Task Request_PostsMultipartToTheExtractEndpointWithTheImageField()
        {
            await Provider().ExtractAsync(MediaKey, default);

            Assert.Equal(HttpMethod.Post, handler.Method);
            Assert.Equal(new Uri("https://ocr.example.com/v1/menus/extract"), handler.RequestUri);
            Assert.Contains("name=image", handler.Body, StringComparison.Ordinal);
            Assert.Contains("filename=menu.jpg", handler.Body, StringComparison.Ordinal);
            Assert.Contains("image/jpeg", handler.Body, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Request_ForAPngSendsThePngContentType()
        {
            storage.Content = Png;

            await Provider().ExtractAsync(MediaKey, default);

            Assert.Contains("image/png", handler.Body, StringComparison.Ordinal);
            Assert.Contains("filename=menu.png", handler.Body, StringComparison.Ordinal);
        }

        [Fact]
        public async Task InvalidMediaKey_FailsWithoutCallingTheService()
        {
            var result = await Provider().ExtractAsync("not-a-key", default);

            Assert.Equal(MenuImportErrors.ExtractionFailed(), result.Error);
            Assert.Equal(0, handler.Calls);
            Assert.Empty(storage.Opened);
        }

        [Fact]
        public async Task MissingFile_FailsWithoutCallingTheService()
        {
            storage.Content = null;

            var result = await Provider().ExtractAsync(MediaKey, default);

            Assert.Equal(MenuImportErrors.ExtractionFailed(), result.Error);
            Assert.Equal(0, handler.Calls);
        }

        [Fact]
        public async Task PdfFile_FailsWithoutCallingTheService()
        {
            storage.Content = Pdf;

            var result = await Provider().ExtractAsync(MediaKey, default);

            Assert.Equal(MenuImportErrors.ExtractionFailed(), result.Error);
            Assert.Equal(0, handler.Calls);
        }

        [Theory]
        [InlineData(413)]
        [InlineData(415)]
        [InlineData(422)]
        [InlineData(429)]
        [InlineData(500)]
        [InlineData(502)]
        [InlineData(503)]
        [InlineData(504)]
        public async Task ErrorStatusCodes_FailWithTheClosedExtractionError(int statusCode)
        {
            handler.Respond = _ => new HttpResponseMessage((HttpStatusCode)statusCode)
            {
                Content = new StringContent("""{"error":{"code":"x","message":"y"}}""", Encoding.UTF8, "application/json"),
            };

            var result = await Provider().ExtractAsync(MediaKey, default);

            Assert.Equal(MenuImportErrors.ExtractionUnavailable(), result.Error);
        }

        [Fact]
        public async Task MalformedJson_Fails()
        {
            handler.Respond = _ => Ok("{ not json");

            var result = await Provider().ExtractAsync(MediaKey, default);

            Assert.Equal(MenuImportErrors.ExtractionUnavailable(), result.Error);
        }

        [Fact]
        public async Task EmptyResponseBody_FailsWithTheUnavailableError()
        {
            handler.Respond = _ => Ok(string.Empty);

            var result = await Provider().ExtractAsync(MediaKey, default);

            Assert.Equal(MenuImportErrors.ExtractionUnavailable(), result.Error);
        }

        [Fact]
        public async Task ResponseWithoutAMenu_Fails()
        {
            handler.Respond = _ => Ok("""{"request_id":"r"}""");

            var result = await Provider().ExtractAsync(MediaKey, default);

            Assert.Equal(MenuImportErrors.ExtractionUnavailable(), result.Error);
        }

        [Fact]
        public async Task EmptyMenu_SucceedsWithNoRows()
        {
            handler.Respond = _ => Ok("""{"request_id":"r","menu":{"categories":[]},"reliability":"low","truncated":true}""");

            var result = await Provider().ExtractAsync(MediaKey, default);

            Assert.True(result.IsSuccess);
            Assert.Empty(result.Value.Items);
        }

        [Fact]
        public async Task NetworkError_Fails()
        {
            handler.Throw = new HttpRequestException("connection refused");

            var result = await Provider().ExtractAsync(MediaKey, default);

            Assert.Equal(MenuImportErrors.ExtractionUnavailable(), result.Error);
        }

        [Fact]
        public async Task Timeout_FailsWithTheClosedExtractionError()
        {
            handler.Throw = new TaskCanceledException("timed out");

            var result = await Provider().ExtractAsync(MediaKey, default);

            Assert.Equal(MenuImportErrors.ExtractionUnavailable(), result.Error);
        }

        [Fact]
        public async Task CallerCancellation_IsNotSwallowed()
        {
            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();
            handler.Throw = new OperationCanceledException(cts.Token);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => Provider().ExtractAsync(MediaKey, cts.Token));
        }

        private static HttpResponseMessage Ok(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        private HttpMenuExtractionProvider Provider() =>
            new(
                storage,
                new HttpClient(handler) { BaseAddress = new Uri("https://ocr.example.com/") },
                NullLogger<HttpMenuExtractionProvider>.Instance);

        private sealed class StubHandler : HttpMessageHandler
        {
            public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => Ok(OkJson);

            public Exception? Throw { get; set; }

            public int Calls { get; private set; }

            public HttpMethod? Method { get; private set; }

            public Uri? RequestUri { get; private set; }

            public string? Body { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                Body = request.Content is null
                    ? null
                    : await request.Content.ReadAsStringAsync(cancellationToken);

                if (Throw is not null)
                {
                    throw Throw;
                }

                return Respond(request);
            }
        }
    }
}
