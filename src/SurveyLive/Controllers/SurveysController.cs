using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SurveyLive.Data;
using SurveyLive.Models;

namespace SurveyLive.Controllers;

[Route("surveys")]
public class SurveysController(SurveyDbContext db, BrowserIdentity browser) : Controller
{
    [HttpGet("new")]
    public IActionResult Create() => View(new SurveyInput());

    [HttpPost("new")]
    public async Task<IActionResult> Create(SurveyInput input)
    {
        var title = input.Title?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 150)
            ModelState.AddModelError("", "Въведете заглавие до 150 знака.");
        if (input.Questions.Count is < 1 or > 20)
            ModelState.AddModelError("", "Добавете между 1 и 20 въпроса.");

        var survey = new Survey { Title = title ?? "", OwnerId = browser.Id };
        foreach (var item in input.Questions)
        {
            var position = survey.Questions.Count + 1;
            var options = item.GetOptions();
            if (string.IsNullOrWhiteSpace(item.Text) || item.Text.Trim().Length > 300)
                ModelState.AddModelError("", $"Въпрос {position} трябва да съдържа текст до 300 знака.");
            if (options.Length is < 2 or > 10 || options.Any(o => o.Length > 200) ||
                options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Length)
                ModelState.AddModelError("", $"Въпрос {position} изисква от 2 до 10 различни варианта до 200 знака всеки.");
            survey.Questions.Add(new Question
            {
                Text = item.Text?.Trim() ?? "", Position = position,
                Options = options.Select((text, i) => new AnswerOption { Text = text, Position = i + 1 }).ToList()
            });
        }

        if (!ModelState.IsValid)
        {
            if (input.Questions.Count == 0) input.Questions.Add(new QuestionInput());
            return View(input);
        }
        db.Surveys.Add(survey);
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id = survey.Id });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var survey = await db.Surveys.AsNoTracking().AsSplitQuery()
            .Include(s => s.Questions.OrderBy(q => q.Position)).ThenInclude(q => q.Options.OrderBy(o => o.Position))
            .SingleOrDefaultAsync(s => s.Id == id && s.OwnerId == browser.Id);
        if (survey == null) return NotFound();
        var sessions = await db.SurveySessions.Where(s => s.SurveyId == id)
            .OrderByDescending(s => s.Id).ToListAsync();
        return View(new SurveyDetails(survey, sessions));
    }

    // Serialize changes to a survey with the first session start, which freezes its draft.
    private Task<Survey?> LockSurvey(int id) => db.Surveys.FromSqlInterpolated(
        $"SELECT * FROM Surveys WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id} AND OwnerId = {browser.Id}")
        .SingleOrDefaultAsync();

    [HttpPost("{id:int}/rename")]
    public async Task<IActionResult> Rename(int id, string? title)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var survey = await LockSurvey(id);
        if (survey == null) return NotFound();
        title = title?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 150)
            TempData["Notice"] = "Въведете заглавие до 150 знака.";
        else if (await db.SurveySessions.AnyAsync(s => s.SurveyId == id))
            TempData["Notice"] = "След стартиране на сесия заглавието се запазва в историята.";
        else
            survey.Title = title;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        if (await LockSurvey(id) == null) return NotFound();
        if (await db.SurveySessions.AnyAsync(s => s.SurveyId == id))
        {
            TempData["Notice"] = "Анкетата има история на провежданията и се запазва.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var questions = db.Questions.Where(q => q.SurveyId == id);
        await db.AnswerOptions.Where(o => questions.Any(q => q.Id == o.QuestionId)).ExecuteDeleteAsync();
        await questions.ExecuteDeleteAsync();
        await db.Surveys.Where(s => s.Id == id).ExecuteDeleteAsync();
        await tx.CommitAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpPost("{id:int}/start")]
    public async Task<IActionResult> Start(int id)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        if (await LockSurvey(id) == null) return NotFound();
        var session = await db.SurveySessions.FirstOrDefaultAsync(s => s.SurveyId == id && s.IsActive);
        if (session == null)
        {
            session = new SurveySession { SurveyId = id, IsActive = true };
            db.SurveySessions.Add(session);
            for (var attempt = 0; ; attempt++)
            {
                session.JoinCode = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
                try { await db.SaveChangesAsync(); break; }
                catch (DbUpdateException e) when (attempt < 5 && e.InnerException is SqlException { Number: 2601 or 2627 })
                { /* Retry a collision on the unique join code. */ }
            }
        }
        await tx.CommitAsync();
        return RedirectToAction("Results", "Sessions", new { id = session.Id });
    }
}
