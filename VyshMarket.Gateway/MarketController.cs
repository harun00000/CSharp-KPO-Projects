using Microsoft.AspNetCore.Mvc;

public class MarketController : ControllerBase
{
    private readonly IHttpClientFactory clientFactory;

    public MarketController(IHttpClientFactory clientFactory)
    {
        this.clientFactory = clientFactory;
    }

    [HttpPost("orders/{userId:int}")]
    public Task<IActionResult> CreateOrder([FromRoute] int userId, [FromQuery] decimal amount, [FromQuery] string? description = null)
    {
        return ForwardAsync("Orders", userId);
    }

    [HttpGet("orders/{userId:int}")]
    public Task<IActionResult> GetOrders([FromRoute] int userId)
    {
        return ForwardAsync("Orders", userId);
    }

    [HttpGet("orders/{userId:int}/{orderId:int}")]
    public Task<IActionResult> GetOrder([FromRoute] int userId, [FromRoute] int orderId)
    {
        return ForwardAsync("Orders", userId);
    }

    [HttpPost("accounts/{userId:int}")]
    public Task<IActionResult> CreateAccount([FromRoute] int userId)
    {
        return ForwardAsync("Payments", userId);
    }

    [HttpPost("accounts/{userId:int}/top-up")]
    public Task<IActionResult> TopUp([FromRoute] int userId, [FromQuery] decimal amount)
    {
        return ForwardAsync("Payments", userId);
    }

    [HttpGet("accounts/{userId:int}/balance")]
    public Task<IActionResult> GetBalance([FromRoute] int userId)
    {
        return ForwardAsync("Payments", userId);
    }

    private async Task<IActionResult> ForwardAsync(string service, int userId)
    {
        if (userId <= 0)
        {
            return BadRequest("ID пользователя должен быть больше нуля:(");
        }

        using HttpClient client = clientFactory.CreateClient(service);
        string path = Request.Path.Value + Request.QueryString.Value;
        using HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(Request.Method), path);
        if (Request.Headers.TryGetValue("Accept", out var accept))
        {
            request.Headers.TryAddWithoutValidation("Accept", accept.ToArray());
        }

        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, HttpContext.RequestAborted);
            byte[] body = await response.Content.ReadAsByteArrayAsync(HttpContext.RequestAborted);
            Response.StatusCode = (int)response.StatusCode;
            Response.ContentType = response.Content.Headers.ContentType?.ToString();
            if (response.Headers.Location is Uri location)
            {
                Response.Headers.Location = location.IsAbsoluteUri ? location.PathAndQuery : location.ToString();
            }

            await Response.Body.WriteAsync(body, HttpContext.RequestAborted);
            return new EmptyResult();
        }
        catch (HttpRequestException)
        {
            return StatusCode(503, $"Сервис {service} недоступен:(");
        }
        catch (OperationCanceledException) when (!HttpContext.RequestAborted.IsCancellationRequested)
        {
            return StatusCode(504, $"Сервис {service} не ответил вовремя:(");
        }
    }
}
