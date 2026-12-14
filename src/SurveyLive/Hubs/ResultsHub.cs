using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SurveyLive.Data;

namespace SurveyLive.Hubs;

public class ResultsHub(SurveyDbContext db, BrowserIdentity browser) : Hub
{
    public async Task Watch(int sessionId)
    {
        var owner = browser.Id;
        if (!await db.SurveySessions.AnyAsync(s => s.Id == sessionId &&
            db.Surveys.Any(a => a.Id == s.SurveyId && a.OwnerId == owner)))
            throw new HubException("Сесията е недостъпна.");

        await Groups.AddToGroupAsync(Context.ConnectionId, sessionId.ToString());
    }
}
