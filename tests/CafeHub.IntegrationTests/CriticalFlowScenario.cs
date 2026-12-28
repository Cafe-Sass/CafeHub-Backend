using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CafeHub.IntegrationTests
{
    internal sealed class CriticalFlowScenario : IDisposable
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private static readonly byte[] SamplePng = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

        private readonly HttpClient client;

        private CriticalFlowScenario(
            HttpClient client,
            string slug,
            Guid branchId,
            Guid tableId,
            string tableCode,
            Guid productId,
            Guid sizeId,
            decimal price,
            string guestName,
            string guestDevice)
        {
            this.client = client;
            Slug = slug;
            BranchId = branchId;
            TableId = tableId;
            TableCode = tableCode;
            ProductId = productId;
            SizeId = sizeId;
            Price = price;
            GuestName = guestName;
            GuestDevice = guestDevice;
        }

        public string Slug { get; }

        public Guid BranchId { get; }

        public Guid TableId { get; }

        public string TableCode { get; }

        public Guid ProductId { get; }

        public Guid SizeId { get; }

        public decimal Price { get; }

        public string GuestName { get; }

        public string GuestDevice { get; }

        public static async Task<CriticalFlowScenario> CreateAsync(
            CafeHubAppFixture fixture,
            ProvisionedTenant tenant,
            string label)
        {
            var client = await LoginAsync(fixture, tenant);
            var slug = tenant.Slug;

            using var branchResponse = await SendAsync(
                client,
                HttpMethod.Post,
                slug,
                "/branches",
                new
                {
                    name = $"Critical Flow {label}",
                    address = "Critical Flow Street",
                    contactPhone = "01000000001",
                    openingHoursSummary = "Always open",
                });
            var branch = await ReadAsync<BranchDto>(branchResponse, HttpStatusCode.Created);

            using var tableResponse = await SendAsync(
                client,
                HttpMethod.Post,
                slug,
                $"/branches/{branch.Id}/tables",
                new { label = $"CF {label}" });
            var table = await ReadAsync<TableDto>(tableResponse, HttpStatusCode.Created);
            if (string.IsNullOrWhiteSpace(table.QrCode))
            {
                throw new InvalidOperationException("The created table did not return a QR code.");
            }

            using var categoryResponse = await SendAsync(
                client,
                HttpMethod.Post,
                slug,
                "/menu/categories",
                new { name = $"Critical Flow {label}", sortOrder = 1 });
            var category = await ReadAsync<CategoryDto>(categoryResponse, HttpStatusCode.Created);

            using var productResponse = await SendAsync(
                client,
                HttpMethod.Post,
                slug,
                "/menu/products",
                new
                {
                    categoryId = category.Id,
                    name = $"Critical Flow {label} Product",
                    description = (string?)null,
                    ingredients = (string?)null,
                    kind = "Drink",
                    caffeine = false,
                    preparationMinutes = 1,
                    sortOrder = 1,
                    sizes = new[]
                    {
                        new { id = (Guid?)null, name = "Regular", price = 12.50m, isDefault = true },
                    },
                    addons = Array.Empty<object>(),
                    tags = Array.Empty<object>(),
                });
            var product = await ReadAsync<ProductDto>(productResponse, HttpStatusCode.Created);
            var size = product.Sizes.Single();

            return new CriticalFlowScenario(
                client,
                slug,
                branch.Id,
                table.Id,
                table.QrCode,
                product.Id,
                size.Id,
                size.Price,
                "Critical Flow Guest",
                "critical-flow-guest-device");
        }

        public static async Task<HttpClient> LoginAsync(CafeHubAppFixture fixture, ProvisionedTenant tenant)
        {
            var client = fixture.CreateClient();
            using var loginResponse = await client.PostAsJsonAsync(
                $"/t/{tenant.Slug}/api/v1/auth/login",
                new { email = tenant.OwnerEmail, password = CafeHubAppFixture.OwnerPassword },
                JsonOptions);
            var tokens = await ReadAsync<LoginDto>(loginResponse, HttpStatusCode.OK);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            return client;
        }

        public static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expectedStatus)
        {
            var body = await response.Content.ReadAsStringAsync();
            if (response.StatusCode != expectedStatus)
            {
                throw new InvalidOperationException(
                    $"Expected HTTP {(int)expectedStatus} but received {(int)response.StatusCode}: {body}");
            }

            return JsonSerializer.Deserialize<T>(body, JsonOptions)
                ?? throw new InvalidOperationException($"The response for {typeof(T).Name} was empty.");
        }

        public static async Task<T> ReadSuccessAsync<T>(HttpResponseMessage response)
        {
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"Expected a success status but received {(int)response.StatusCode}: {body}");
            }

            return JsonSerializer.Deserialize<T>(body, JsonOptions)
                ?? throw new InvalidOperationException($"The response for {typeof(T).Name} was empty.");
        }

        public object OrderBody(int quantity)
        {
            return new
            {
                code = TableCode,
                serviceType = "DineIn",
                guestDisplayName = GuestName,
                expectedTotal = Price * quantity,
                lines = new[]
                {
                    new
                    {
                        productId = ProductId,
                        sizeId = SizeId,
                        addonIds = Array.Empty<Guid>(),
                        quantity,
                        expectedUnitPrice = Price,
                        expectedAddonPrices = Array.Empty<decimal>(),
                    },
                },
            };
        }

        public static string NewKey(string prefix) => $"cf-{prefix}-{Guid.NewGuid():N}";

        public Task<HttpResponseMessage> GetAsync(string path) =>
            SendAsync(client, HttpMethod.Get, Slug, path, body: null);

        public Task<HttpResponseMessage> PostAsync(string path, object? body) =>
            SendAsync(client, HttpMethod.Post, Slug, path, body);

        public Task<HttpResponseMessage> PutAsync(string path, object? body) =>
            SendAsync(client, HttpMethod.Put, Slug, path, body);

        public Task<HttpResponseMessage> SubmitOrderAsync(object body, string? idempotencyKey, string? guestDevice = null)
        {
            var headers = new List<(string Name, string Value)>();
            if (idempotencyKey is not null)
            {
                headers.Add(("Idempotency-Key", idempotencyKey));
            }

            if (guestDevice is not null)
            {
                headers.Add(("X-Guest-Device", guestDevice));
            }

            return SendAsync(client, HttpMethod.Post, Slug, "/guest/orders", body, headers);
        }

        public async Task<PrintingSetup> ConfigurePrintingAsync(string label)
        {
            using var stationResponse = await PostAsync(
                $"/branches/{BranchId}/stations",
                new { name = $"Critical Flow {label} Station", sortOrder = 1 });
            var station = await ReadAsync<StationDto>(stationResponse, HttpStatusCode.Created);

            using var printerResponse = await PostAsync(
                $"/branches/{BranchId}/printers",
                new
                {
                    name = $"Critical Flow {label} Printer",
                    stationId = station.Id,
                    profile = "Escpos80mm",
                    connectionKind = "Lan",
                });
            var printer = await ReadAsync<PrinterDto>(printerResponse, HttpStatusCode.Created);

            using var routeResponse = await PutAsync(
                $"/branches/{BranchId}/print-routes",
                new { stationId = station.Id, documentType = "OrderTicket", printerId = printer.Id });
            var route = await ReadAsync<PrintRouteDto>(routeResponse, HttpStatusCode.OK);

            var assignmentPath = $"/branches/{BranchId}/menu/products/{ProductId}/station-assignment";
            using var assignmentResponse = await GetAsync(assignmentPath);
            var assignment = await ReadAsync<AssignmentDto>(assignmentResponse, HttpStatusCode.OK);
            using var assignedResponse = await PutAsync(
                assignmentPath,
                new { stationId = station.Id, concurrencyToken = assignment.ConcurrencyToken });
            var assigned = await ReadAsync<AssignmentDto>(assignedResponse, HttpStatusCode.OK);
            if (assigned.Assignment?.StationId != station.Id)
            {
                throw new InvalidOperationException("The product station assignment was not stored.");
            }

            return new PrintingSetup(station.Id, printer.Id, route.Id);
        }

        public async Task<IReadOnlyList<PrintJobDto>> GetOrderTicketJobsAsync()
        {
            using var response = await GetAsync($"/branches/{BranchId}/print-jobs");
            return await ReadAsync<IReadOnlyList<PrintJobDto>>(response, HttpStatusCode.OK);
        }

        public async Task<int> CountOrdersAsync()
        {
            using var response = await GetAsync(
                $"/orders?BranchId={BranchId}&PageSize=100&IncludeTotalCount=true");
            var page = await ReadAsync<FeedPageDto>(response, HttpStatusCode.OK);
            return page.TotalCount
                ?? throw new InvalidOperationException("The order feed did not return a total count.");
        }

        public Task<HttpResponseMessage> GetAsThisUserAsync(string slug, string path) =>
            SendAsync(client, HttpMethod.Get, slug, path, body: null);

        public Task<HttpResponseMessage> PostOnSlugAsync(string slug, string path) =>
            SendAsync(client, HttpMethod.Post, slug, path, body: null);

        public async Task<WifiSetup> ConfigureWifiAsync(string label, int voucherCount)
        {
            using var settingsResponse = await GetAsync("/wifi/settings");
            var settings = await ReadAsync<WifiSettingsDto>(settingsResponse, HttpStatusCode.OK);
            if (!string.Equals(settings.Policy, "Paid", StringComparison.Ordinal))
            {
                using var updateResponse = await PutAsync(
                    "/wifi/settings",
                    new { policy = "Paid", concurrencyToken = settings.ConcurrencyToken });
                await ReadSuccessAsync<WifiSettingsDto>(updateResponse);
            }

            using var packageResponse = await PostAsync(
                "/wifi/packages",
                new
                {
                    name = $"Critical Flow WiFi {label}",
                    durationMinutes = 60,
                    speedMbps = 10m,
                    dataMode = "Unlimited",
                    quotaMb = (int?)null,
                    price = 25m,
                    sortOrder = 1,
                });
            var package = await ReadAsync<WifiPackageDto>(packageResponse, HttpStatusCode.Created);

            var codes = Enumerable.Range(0, voucherCount)
                .Select(_ => $"CF{label.ToUpperInvariant()}{Guid.NewGuid():N}")
                .ToArray();
            using var importResponse = await PostAsync(
                $"/wifi/packages/{package.Id}/vouchers/import",
                new { codes });
            var imported = await ReadAsync<WifiImportDto>(importResponse, HttpStatusCode.OK);
            if (imported.Added != voucherCount)
            {
                throw new InvalidOperationException($"Expected {voucherCount} imported vouchers but was {imported.Added}.");
            }

            using var wifiQrResponse = await GetAsync($"/branches/{BranchId}/wifi/qr");
            var wifiQr = await ReadAsync<WifiQrDto>(wifiQrResponse, HttpStatusCode.OK);
            var wifiCode = new Uri(wifiQr.Url).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Last();
            return new WifiSetup(package.Id, wifiCode);
        }

        public Task<HttpResponseMessage> SubmitAssistedAsync(object body, string? idempotencyKey)
        {
            return SendAsync(
                client,
                HttpMethod.Post,
                Slug,
                "/orders/assisted",
                body,
                idempotencyKey is null ? null : new[] { ("Idempotency-Key", idempotencyKey) });
        }

        public object AssistedOrderBody(int quantity)
        {
            return new
            {
                tableId = TableId,
                serviceType = "DineIn",
                guestDisplayName = GuestName,
                expectedTotal = Price * quantity,
                lines = new[]
                {
                    new
                    {
                        productId = ProductId,
                        sizeId = SizeId,
                        addonIds = Array.Empty<Guid>(),
                        quantity,
                        expectedUnitPrice = Price,
                        expectedAddonPrices = Array.Empty<decimal>(),
                    },
                },
            };
        }

        public Task<HttpResponseMessage> SubmitWifiOrderAsync(
            string code,
            Guid packageId,
            string guestDisplayName,
            string idempotencyKey)
        {
            return SendAsync(
                client,
                HttpMethod.Post,
                Slug,
                $"/guest/wifi/{code}/orders",
                new { packageId, guestDisplayName },
                new[] { ("Idempotency-Key", idempotencyKey) });
        }

        public async Task<HttpResponseMessage> SubmitPaymentProofAsync(
            string billReference,
            decimal claimedAmount,
            string idempotencyKey)
        {
            using var content = new MultipartFormDataContent();
            var image = new ByteArrayContent(SamplePng);
            image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content.Add(image, "image", "proof.png");
            content.Add(
                new StringContent(claimedAmount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                "claimedAmount");
            content.Add(new StringContent("Settlement proof"), "note");

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"/t/{Slug}/api/v1/guest/bills/{billReference}/payment-proofs")
            {
                Content = content,
            };
            request.Headers.Add("Idempotency-Key", idempotencyKey);
            return await client.SendAsync(request);
        }

        public Task<HttpResponseMessage> CashPaymentAsync(
            Guid billId,
            decimal amount,
            Guid? orderId,
            string idempotencyKey)
        {
            return SendAsync(
                client,
                HttpMethod.Post,
                Slug,
                $"/bills/{billId}/payments/cash",
                new { amount, orderId },
                new[] { ("Idempotency-Key", idempotencyKey) });
        }

        public void Dispose()
        {
            client.Dispose();
        }

        public static async Task<HttpResponseMessage> SendAsync(
            HttpClient client,
            HttpMethod method,
            string slug,
            string path,
            object? body,
            IEnumerable<(string Name, string Value)>? headers = null)
        {
            using var request = new HttpRequestMessage(method, $"/t/{slug}/api/v1{path}");
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: JsonOptions);
            }

            if (headers is not null)
            {
                foreach (var (name, value) in headers)
                {
                    request.Headers.TryAddWithoutValidation(name, value);
                }
            }

            return await client.SendAsync(request);
        }

        public sealed record LoginDto(string AccessToken);

        public sealed record StaffDto(Guid Id);

        public sealed record RoleDto(Guid Id);

        public sealed record WifiSetup(Guid PackageId, string WifiCode);

        public sealed record OwnerRegistrationDto(Guid RequestId, Guid PlanVersionId, string State, bool IsDuplicate);

        public sealed record PaymentPageDto(IReadOnlyList<PaymentItemDto> Items);

        public sealed record PaymentItemDto(Guid Id, string Status, decimal Amount, decimal? ClaimedAmount);

        public sealed record PaymentProofDto(Guid PaymentId, string Status, decimal ClaimedAmount);

        public sealed record BranchDto(Guid Id);

        public sealed record TableDto(Guid Id, string? QrCode);

        public sealed record CategoryDto(Guid Id);

        public sealed record ProductDto(Guid Id, IReadOnlyList<SizeDto> Sizes);

        public sealed record SizeDto(Guid Id, decimal Price, bool IsDefault);

        public sealed record QrContextDto(Guid TableId);

        public sealed record MenuPageDto(IReadOnlyList<MenuItemDto> Items);

        public sealed record MenuItemDto(Guid Id, IReadOnlyList<SizeDto> Sizes);

        public sealed record OrderDto(int OrderNumber, string PublicReference, string Status, decimal TotalAmount);

        public sealed record OrderStatusDto(
            int OrderNumber,
            string Status,
            string? BillReference,
            decimal TotalAmount,
            IReadOnlyList<OrderItemDto> Items);

        public sealed record OrderItemDto(string? WifiCode);

        public sealed record FeedPageDto(IReadOnlyList<FeedItemDto> Items, int? TotalCount);

        public sealed record FeedItemDto(Guid Id, int OrderNumber, string GuestDisplayName);

        public sealed record DecisionDto(Guid OrderId, string Status);

        public sealed record BillPageDto(IReadOnlyList<BillItemDto> Items);

        public sealed record BillItemDto(Guid Id, string PublicReference);

        public sealed record BillDto(
            Guid Id,
            string Status,
            decimal TotalAmount,
            decimal PaidAmount,
            decimal RemainingAmount,
            Guid? ReceiptId);

        public sealed record CashPaymentDto(Guid PaymentId, decimal Amount);

        public sealed record ReceiptDto(string ReceiptNumber, decimal TotalAmount, decimal PaidAmount);

        public sealed record WifiSettingsDto(string Policy, string ConcurrencyToken);

        public sealed record WifiPackageDto(Guid Id);

        public sealed record WifiImportDto(int Added);

        public sealed record VoucherSummaryDto(int Available, int Assigned);

        public sealed record WifiQrDto(string Url);

        public sealed record StationDto(Guid Id);

        public sealed record PrinterDto(Guid Id, Guid? StationId);

        public sealed record PrintRouteDto(Guid Id, Guid? StationId, string DocumentType, Guid PrinterId);

        public sealed record PrintJobDto(
            Guid Id,
            Guid PrinterId,
            string DocumentType,
            string SourceType,
            Guid SourceId,
            string Status);

        public sealed record AssignmentDto(AssignmentItemDto? Assignment, string ConcurrencyToken);

        public sealed record AssignmentItemDto(Guid StationId);

        public sealed record PrintingSetup(Guid StationId, Guid PrinterId, Guid RouteId);
    }
}
