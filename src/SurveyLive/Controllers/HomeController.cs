using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SurveyLive.Data;
using SurveyLive.Models;

namespace SurveyLive.Controllers;

public class HomeController(SurveyDbContext db, BrowserIdentity browser) : Controller
{
    public async Task<IActionResult> Index()
    {
        var owner = browser.Id;
        var surveys = await db.Surveys.Where(s => s.OwnerId == owner)
            .OrderByDescending(s => s.Id)
            .Select(s => new SurveyRow(s.Id, s.Title, s.Questions.Count,
                db.SurveySessions.Count(session => session.SurveyId == s.Id))).ToListAsync();
        return View(surveys);
    }
}
