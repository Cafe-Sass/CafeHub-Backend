using System.Net.Http.Headers;
using System.Text.Json;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Menu;
using CafeHub.Application.Menu.Extraction;
using Microsoft.Extensions.Logging;

namespace CafeHub.Infrastructure.Menu
{
    public sealed class HttpMenuExtractionProvider(
        IMediaStorage mediaStorage,
        HttpClient httpClient,
        ILogger<HttpMenuExtractionProvider> logger) : IMenuExtractionProvider
    {
        internal const string ExtractPath = "v1/menus/extract";
        internal const string ImageFieldName = "image";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        public async Task<Result<MenuExtractionResult>> ExtractAsync(
            string mediaKey, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(mediaKey);

            if (!MediaKey.TryParse(mediaKey, out var key) || key is null)
            {
                logger.LogWarning("Menu extraction skipped: the stored media key is not valid.");
                return Failed();
            }

            await using var opened = await mediaStorage.OpenAsync(key, cancellationToken);
            if (opened is null)
            {
                logger.LogWarning("Menu extraction skipped: the stored media file was not found.");
                return Failed();
            }

            var stream = opened;
            if (!opened.CanSeek)
            {
                var buffer = new MemoryStream();
                await opened.CopyToAsync(buffer, cancellationToken);
                stream = buffer;
            }

            stream.Position = 0;
            var contentType = MediaFileValidator.Detect(stream);
            stream.Position = 0;
            if (contentType is not (MediaContentType.Jpeg or MediaContentType.Png or MediaContentType.Webp))
            {
                logger.LogWarning(
                    "Menu extraction skipped: the extraction service reads JPG, PNG or WebP images only (detected {ContentType}).",
                    contentType?.ToString() ?? "unknown");
                return Failed();
            }

            try
            {
                using var form = new MultipartFormDataContent();
                var file = new StreamContent(stream);
                file.Headers.ContentType = new MediaTypeHeaderValue(MediaContentTypes.ToContentType(contentType.Value));
                form.Add(file, ImageFieldName, FileNameFor(contentType.Value));

                using var response = await httpClient.PostAsync(ExtractPath, form, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    logger.LogWarning(
                        "Menu extraction service returned status {StatusCode}.", (int)response.StatusCode);
                    return Unavailable();
                }

                await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
                var parsed = await JsonSerializer.DeserializeAsync<MenuExtractionApiResponse>(
                    body, JsonOptions, cancellationToken);
                if (parsed?.Menu?.Categories is null)
                {
                    logger.LogWarning("Menu extraction service returned a response without a menu.");
                    return Unavailable();
                }

                var result = MenuExtractionApiMapper.Map(parsed);
                logger.LogInformation(
                    "Menu extraction completed. RequestId {RequestId}, Reliability {Reliability}, Truncated {Truncated}, Rows {Rows}.",
                    parsed.RequestId,
                    parsed.Reliability,
                    parsed.Truncated,
                    result.Items.Count);
                return Result.Success(result);
            }
            catch (HttpRequestException exception)
            {
                logger.LogWarning(exception, "Menu extraction service could not be reached.");
                return Unavailable();
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("Menu extraction service timed out.");
                return Unavailable();
            }
            catch (JsonException exception)
            {
                logger.LogWarning(exception, "Menu extraction service returned malformed JSON.");
                return Unavailable();
            }
        }

        private static Result<MenuExtractionResult> Failed() =>
            Result.Failure<MenuExtractionResult>(MenuImportErrors.ExtractionFailed());

        private static Result<MenuExtractionResult> Unavailable() =>
            Result.Failure<MenuExtractionResult>(MenuImportErrors.ExtractionUnavailable());

        private static string FileNameFor(MediaContentType contentType) => contentType switch
        {
            MediaContentType.Png => "menu.png",
            MediaContentType.Webp => "menu.webp",
            _ => "menu.jpg",
        };
    }
}
