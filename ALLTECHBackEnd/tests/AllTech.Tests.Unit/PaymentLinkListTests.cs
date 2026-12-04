using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Merchants.Implementation.HttpClients;

namespace AllTech.Tests.Unit;

/// <summary>
/// The Payment API returns payment links a page at a time ({ items, totalPages, ... }); the merchant
/// portal's list used to fail with HTTP 500 because the Merchant module expected a bare array.
/// </summary>
public class PaymentLinkListTests
{
    private sealed class PagedPaymentApi(int total) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.PathAndQuery);
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            var page = int.Parse(query["page"]!);
            var size = int.Parse(query["pageSize"]!);
            var count = Math.Max(0, Math.Min(size, total - (page - 1) * size));
            var items = Enumerable.Range((page - 1) * size, count).Select(i => new
            {
                id = Guid.NewGuid(), merchantId = Guid.NewGuid(), slug = $"link-{i}", url = $"https://pay.test/{i}", title = $"Link {i}",
                mode = "basic", amount = 1000, currency = "ETB", lineItems = Array.Empty<object>(), status = "Active",
                usesCount = 0, invites = Array.Empty<object>(), createdAtUtc = DateTime.UtcNow
            });
            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                success = true,
                data = new { page, pageSize = size, totalCount = total, totalPages = (total + size - 1) / size, items }
            });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private static (PaymentApiClient Client, PagedPaymentApi Api) Create(int total)
    {
        var api = new PagedPaymentApi(total);
        var http = new HttpClient(api) { BaseAddress = new Uri("http://payment.test/") };
        return (new PaymentApiClient(http, NullLogger<PaymentApiClient>.Instance), api);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 1)]
    [InlineData(100, 1)]
    [InlineData(250, 3)]
    public async Task EveryPageOfLinksIsReturned(int total, int expectedRequests)
    {
        var (client, api) = Create(total);

        var links = await client.GetPaymentLinksAsync(Guid.NewGuid());

        Assert.Equal(total, links.Count);
        Assert.Equal(expectedRequests, api.Requests.Count);
        Assert.Equal(total, links.Select(l => l.Slug).Distinct().Count());
    }
}
