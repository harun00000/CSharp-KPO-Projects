using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("orders/{userId:int}")]
public class OrdersController : ControllerBase
{
    private readonly OrderService orderService;

    public OrdersController(OrderService orderService)
    {
        this.orderService = orderService;
    }

    [HttpPost]
    public IActionResult Create(int userId, [FromQuery] decimal amount, [FromQuery] string? description = null)
    {
        if (userId <= 0)
        {
            return BadRequest("ID пользователя должен быть больше нуля:(");
        }

        CustomerOrder order;
        try
        {
            order = orderService.CreateOrder(userId, amount, description ?? "");
        }
        catch (ArgumentOutOfRangeException exception) when (exception.ParamName == nameof(amount)) // inly for parametr amount
        {
            return BadRequest("Сумма заказа должна быть больше нуля:(");
        }

        return CreatedAtAction(nameof(GetCustomerOrder), new { userId, orderId = order.Id }, order);
    }

    [HttpGet]
    public IActionResult GetAllCustomerOrders(int userId)
    {
        if (userId <= 0)
        {
            return BadRequest("ID пользователя должен быть больше нуля:(");
        }

        return Ok(orderService.GetAllCustomerOrders(userId));
    }

    [HttpGet("{orderId:int}")]
    public IActionResult GetCustomerOrder(int userId, int orderId)
    {
        if (userId <= 0)
        {
            return BadRequest("ID пользователя должен быть больше нуля:(");
        }

        CustomerOrder? order = orderService.GetCustomerOrder(userId, orderId);
        if (order == null)
        {
            return NotFound("Заказ не найден:(");
        }

        return Ok(order);
    }
}
