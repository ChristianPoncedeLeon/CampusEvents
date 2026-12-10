using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using CampusEvents.Models;

namespace CampusEvents.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    // Reached by the non-Development exception handler for both GET and POST failures (no verb
    // attribute). It reads no fault details from the request and never caches error content.
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
