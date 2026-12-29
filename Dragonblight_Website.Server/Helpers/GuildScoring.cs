namespace Dragonblight_Website.Server.Helpers;

//a character's best rating in one bracket. Shuffle and Blitz have a ladder per spec, and Ladder says which one it is from
public record GuildRating(string Bracket, string Ladder, int Rating, int Won, int Lost);

public record GuildName(string Name, string Slug, string RealmSlug, string RealmName, string Faction)
{
    //a guild's name is only unique on its realm
    public string Key => RealmSlug + "/" + Slug;
}

//a character on the ladders, and the guild their profile named
public record RatedCharacter
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string RealmSlug { get; init; }
    public required string ClassName { get; init; }
    //the spec they were last seen in, "" when unknown
    public string SpecName { get; init; } = "";
    //the same for every character of one account, so alts count as one person
    public required string Person { get; init; }
    public GuildName? Guild { get; init; }
    public required DateTimeOffset SeenAt { get; init; }
    public required List<GuildRating> Ratings { get; init; }
}

public record RankedGuild
{
    public required GuildName Guild { get; init; }
    public required int Score { get; init; }
    //people with a rating, alts counted once
    public required int Rated { get; init; }
    public required Dictionary<string, int> Averages { get; init; }
    public required Dictionary<string, List<RatedCharacter>> Best { get; init; }
}

//Ranks guilds by their best PvP players
public static class GuildScoring
{
    //the score is the average of this many people's best ratings, and an empty place counts as 0
    public const int ScorePlayers = 10;
    //a bracket's average needs this many people
    public const int BracketPlayers = 3;
    //a guild page lists this many people a bracket
    private const int BracketShown = 10;

    //"shuffle-rogue-subtlety" and "shuffle-overall" are both Shuffle
    public static string BracketOf(string ladder) => ladder.Split('-')[0];

    //a character's highest rating in each bracket. A spec's own ladder is kept over the overall one, since cutoffs are per spec
    public static List<GuildRating> BestPerBracket(IEnumerable<GuildRating> ratings)
    {
        return ratings.GroupBy(r => r.Bracket)
            .Select(bracket => bracket.OrderByDescending(r => r.Rating).ThenBy(r => r.Ladder.EndsWith("-overall")).First())
            .ToList();
    }

    //the ratings a character has from any of these ladders
    public static List<GuildRating> RatingsFrom(RatedCharacter character, IReadOnlyCollection<string> ladders)
    {
        return character.Ratings.Where(r => ladders.Contains(r.Ladder)).ToList();
    }

    //A guild lists one character of each person, so a character missing from it would be someone's alt. Hidden characters
    //count as people of their own, and everyone does while it isn't known who is hidden (null)
    public static List<RatedCharacter> Apart(IEnumerable<RatedCharacter> characters, HiddenAlts? hidden)
    {
        var apart = new List<RatedCharacter>();
        foreach (var character in characters)
        {
            if (hidden == null || hidden.Contains(character.Id, character.RealmSlug, character.Name))
            {
                apart.Add(character with { Person = "id-" + character.Id });
            }
            else
            {
                apart.Add(character);
            }
        }
        return apart;
    }

    //every guild with a rated character, best score first
    public static List<RankedGuild> Rank(IEnumerable<RatedCharacter> characters)
    {
        var guilds = new List<RankedGuild>();
        foreach (var members in characters.Where(c => c.Guild != null && c.Ratings.Count > 0).GroupBy(c => c.Guild!.Key))
        {
            var people = members.GroupBy(c => c.Person).ToList();
            var top = people.Select(person => person.Max(c => c.Ratings.Max(r => r.Rating)))
                .OrderByDescending(rating => rating)
                .Take(ScorePlayers);
            var averages = new Dictionary<string, int>();
            var best = new Dictionary<string, List<RatedCharacter>>();
            foreach (var bracket in members.SelectMany(c => c.Ratings).Select(r => r.Bracket).Distinct())
            {
                var players = people
                    .Select(person => person.Where(c => RatingIn(c, bracket) != null).MaxBy(c => RatingIn(c, bracket)!.Rating))
                    .OfType<RatedCharacter>()
                    .OrderByDescending(c => RatingIn(c, bracket)!.Rating)
                    .Take(BracketShown)
                    .ToList();
                best[bracket] = players;
                if (players.Count >= BracketPlayers)
                {
                    averages[bracket] = (int)Math.Round(players.Take(BracketPlayers).Average(c => RatingIn(c, bracket)!.Rating));
                }
            }
            guilds.Add(new RankedGuild
            {
                //the newest profile has the guild's current name and faction
                Guild = members.MaxBy(c => c.SeenAt)!.Guild!,
                Score = (int)Math.Round(top.Sum() / (double)ScorePlayers),
                Rated = people.Count,
                Averages = averages,
                Best = best,
            });
        }
        return guilds.OrderByDescending(g => g.Score).ThenByDescending(g => g.Rated).ThenBy(g => g.Guild.Key).ToList();
    }

    //the guilds with an average in a bracket, best first
    public static List<RankedGuild> RankBracket(IEnumerable<RankedGuild> guilds, string bracket)
    {
        return guilds.Where(g => g.Averages.ContainsKey(bracket)).OrderByDescending(g => g.Averages[bracket]).ToList();
    }

    public static GuildRating? RatingIn(RatedCharacter character, string bracket)
    {
        return character.Ratings.FirstOrDefault(r => r.Bracket == bracket);
    }
}
