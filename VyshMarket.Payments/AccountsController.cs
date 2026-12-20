using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("accounts/{userId:int}")]
public class AccountsController : ControllerBase
{
    private readonly AccountService accountService;

    public AccountsController(AccountService accountService)
    {
        this.accountService = accountService;
    }

    [HttpPost]
    public IActionResult Create(int userId)
    {
        if (userId <= 0)
        {
            return BadRequest("ID пользователя должен быть больше нуля:(");
        }

        return Ok(accountService.CreateAccount(userId));
    }

    [HttpPost("top-up")]
    public IActionResult TopUp(int userId, [FromQuery] decimal amount)
    {
        if (userId <= 0)
        {
            return BadRequest("ID пользователя должен быть больше нуля:(");
        }

        if (amount <= 0m)
        {
            return BadRequest("Сумма пополнения должна быть больше нуля:(");
        }

        decimal? balance = accountService.TopUp(userId, amount);
        if (balance == null)
        {
            return NotFound("Счёт не найден:(");
        }

        return Ok(new { userId, balance = balance.Value });
    }

    [HttpGet("balance")]
    public IActionResult GetBalance(int userId)
    {
        if (userId <= 0)
        {
            return BadRequest("ID пользователя должен быть больше нуля:(");
        }

        Account? account = accountService.GetAccount(userId);
        if (account == null)
        {
            return NotFound("Счёт не найден:(");
        }

        return Ok(new { userId, balance = account.Balance });
    }
}
