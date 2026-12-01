using Microsoft.AspNetCore.Mvc;

namespace SkinHolderAPI.Controllers;

public class HomeController : Controller
{
    /// <summary>Muestra la página de inicio de la API.</summary>
    [HttpGet("/")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "text/html")]
    public IActionResult Index() => View();
}
