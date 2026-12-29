using Dragonblight_Website.Server.Helpers;
using Microsoft.EntityFrameworkCore;

//the only class that reads and writes the rating history table
public class RatingHistoryService(IDbContextFactory<HistoryDbContext> historyFactory)
{
    public async Task SaveSnapshots(List<CharacterRatingSnapshot> snapshots)
    {
        await using var history = await historyFactory.CreateDbContextAsync();
        history.RatingSnapshots.AddRange(snapshots);
        await history.SaveChangesAsync();
    }

    //every point saved on these ladders since then, and the last one before that for each character among them
    public async Task<(List<RatingPoint> Before, List<RatingPoint> During)> GetPoints(GameFlavor flavor, string region, string[] ladders, int season, DateTimeOffset since)
    {
        var flavorName = flavor.ToString();
        var regionName = region.ToLower();

        await using var history = await historyFactory.CreateDbContextAsync();
        var points = history.RatingSnapshots
            .AsNoTracking()
            .Where(s => s.Flavor == flavorName && s.Region == regionName && ladders.Contains(s.Bracket) && s.Season == season);
        var during = points.Where(s => s.RecordedAt >= since);
        var before = during
            .Select(s => new { s.CharacterId, s.Bracket })
            .Distinct()
            .SelectMany(c => history.RatingSnapshots
                .Where(s => s.Flavor == flavorName && s.Region == regionName && s.CharacterId == c.CharacterId && s.Bracket == c.Bracket
                    && s.Season == season && s.RecordedAt < since)
                .OrderByDescending(s => s.RecordedAt)
                .Take(1));
        return (await Points(before), await Points(during));
    }

    private static Task<List<RatingPoint>> Points(IQueryable<CharacterRatingSnapshot> snapshots)
        => snapshots.Select(s => new RatingPoint(s.CharacterId, s.Name, s.Realm, s.Bracket, s.Rating, s.Rank, s.Won, s.Lost, s.RecordedAt, s.RatingBefore, s.RankBefore, s.WonBefore, s.LostBefore)).ToListAsync();

    //when a sync last saw that a character had played. A row without the numbers before it only says they came onto the ladder
    public async Task<DateTimeOffset?> GetLastPlayed(GameFlavor flavor, string region, int characterId)
    {
        var flavorName = flavor.ToString();
        await using var history = await historyFactory.CreateDbContextAsync();
        return await history.RatingSnapshots
            .Where(s => s.Flavor == flavorName && s.Region == region && s.CharacterId == characterId && s.WonBefore != null)
            .MaxAsync(s => (DateTimeOffset?)s.RecordedAt);
    }

    public async Task<List<RatingHistoryPoint>> GetRatingHistory(GameFlavor flavor, string region, int characterId, string ladder, int season)
    {
        var flavorName = flavor.ToString();
        var regionName = region.ToLower();

        await using var history = await historyFactory.CreateDbContextAsync();
        //list of rows for a character on a ladder, ordered by time, for a season
        var rows = await history.RatingSnapshots
            .AsNoTracking()
            .Where(s => s.Flavor == flavorName && s.Region == regionName && s.CharacterId == characterId && s.Bracket == ladder && s.Season == season)
            .OrderBy(s => s.RecordedAt)
            .ToListAsync();

        var points = new List<RatingHistoryPoint>();
        int? previousRating = null;
        foreach (var row in rows)
        {
            //same rating as the row before it, so there is nothing new to draw
            if (row.Rating == previousRating)
            {
                continue;
            }
            var change = 0;
            //if there was a change in rating, calculate the change from the previous row
            if (previousRating != null)
            {
                change = row.Rating - previousRating.Value;
            }
            //then add a point to the list of points to return
            points.Add(new RatingHistoryPoint
            {
                Rating = row.Rating,
                Change = change,
                Rank = row.Rank,
                Won = row.Won,
                Lost = row.Lost,
                RecordedAt = row.RecordedAt
            });
            previousRating = row.Rating;
        }
        return points;
    }
}
