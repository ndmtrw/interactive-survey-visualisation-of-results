using System.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SurveyLive.Data;
using SurveyLive.Hubs;
using SurveyLive.Models;

namespace SurveyLive.Controllers;

public class SessionsController(SurveyDbContext db, BrowserIdentity browser, IHubContext<ResultsHub> hub) : Controller
{
    private Task<Survey> LoadSurvey(int id) => db.Surveys.AsNoTracking().AsSplitQuery()
        .Include(s => s.Questions.OrderBy(q => q.Position)).ThenInclude(q => q.Options.OrderBy(o => o.Position))
        .SingleAsync(s => s.Id == id);

    private IQueryable<SurveySession> OwnedSessions() => db.SurveySessions.Where(s =>
        db.Surveys.Any(a => a.Id == s.SurveyId && a.OwnerId == browser.Id));

    [HttpGet("/join")]
    public async Task<IActionResult> Join(string? code)
    {
        if (code == null) return View();
        code = code.Trim();
        if (code.Length == 6 && code.All(char.IsAsciiDigit) &&
            await db.SurveySessions.AnyAsync(s => s.JoinCode == code && s.IsActive))
            return RedirectToAction(nameof(Participate), new { code });
        ViewBag.Error = "Няма отворена сесия с този код. Проверете цифрите при водещия.";
        return View();
    }

    [HttpGet("/join/{code}")]
    public async Task<IActionResult> Participate(string code)
    {
        var session = await db.SurveySessions.AsNoTracking().SingleOrDefaultAsync(s => s.JoinCode == code);
        if (session == null) return RedirectToAction(nameof(Join), new { code });
        var participant = browser.Id;
        var choices = await db.Votes.Where(v => v.SurveySessionId == session.Id && v.ParticipantId == participant)
            .ToDictionaryAsync(v => v.QuestionId, v => v.AnswerOptionId);
        return View(new Participation(session, await LoadSurvey(session.SurveyId), choices));
    }

    [HttpPost("/join/{code}/vote")]
    public async Task<IActionResult> Vote(string code, int questionId, int optionId)
    {
        // Keep the session open until this vote commits, even if the host requests closure.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var session = await db.SurveySessions.SingleOrDefaultAsync(s => s.JoinCode == code);
        if (session == null) return NotFound();
        if (!session.IsActive) return RedirectToAction(nameof(Participate), new { code });
        var valid = await (from q in db.Questions join o in db.AnswerOptions on q.Id equals o.QuestionId
            where q.Id == questionId && q.SurveyId == session.SurveyId && o.Id == optionId select o.Id).AnyAsync();
        if (!valid) return BadRequest("Невалиден отговор за този въпрос.");
        db.Votes.Add(new Vote { SurveySessionId = session.Id, SurveyId = session.SurveyId, QuestionId = questionId,
            AnswerOptionId = optionId, ParticipantId = browser.Id });
        try
        {
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
        {
            TempData["Notice"] = "За този въпрос вече е записан отговор.";
            return RedirectToAction(nameof(Participate), new { code });
        }
        await hub.Clients.Group(session.Id.ToString()).SendAsync("Changed");
        return RedirectToAction(nameof(Participate), new { code });
    }

    [HttpGet("/sessions/{id:int}/results")]
    public async Task<IActionResult> Results(int id, bool chartOnly = false)
    {
        var session = await OwnedSessions().AsNoTracking().SingleOrDefaultAsync(s => s.Id == id);
        if (session == null) return NotFound();
        var counts = await db.Votes.Where(v => v.SurveySessionId == id)
            .GroupBy(v => v.AnswerOptionId).Select(g => new { Option = g.Key, Count = g.Count() })
            .ToDictionaryAsync(v => v.Option, v => v.Count);
        var results = new SessionResults(session, await LoadSurvey(session.SurveyId), counts);
        Response.Headers.CacheControl = "no-store";
        return chartOnly ? PartialView("_Chart", results) : View(results);
    }

    [HttpPost("/sessions/{id:int}/close")]
    public async Task<IActionResult> Close(int id)
    {
        if (!await OwnedSessions().AnyAsync(s => s.Id == id)) return NotFound();
        await OwnedSessions().Where(s => s.Id == id && s.IsActive).ExecuteUpdateAsync(
            update => update.SetProperty(s => s.IsActive, false));
        await hub.Clients.Group(id.ToString()).SendAsync("Changed");
        return RedirectToAction(nameof(Results), new { id });
    }
}
