using ArgentPonyWarcraftClient;

namespace Dragonblight_Website.Server.Helpers;

//a character and the others on its account. SelfId is 0 when the character's id isn't known
public record AltAccount(int SelfId, List<CharacterIdentity> Alts);

//a character its owner hid from alt lists. Id is 0 only on rows from before characters were verified
public record HiddenCharacter(long Id, string Realm, string Name);

//The characters of one game and region their owners hid from alt lists. They are matched by Blizzard's id, so a rename
//or transfer doesn't show them again, and by name only where an id isn't known.
public class HiddenAlts
{
    private readonly HashSet<long> _ids = [];
    private readonly HashSet<string> _names = [];
    private readonly HashSet<string> _namesWithoutId = [];

    public HiddenAlts(IEnumerable<HiddenCharacter> characters)
    {
        foreach (var character in characters)
        {
            var key = Key(character.Realm, character.Name);
            _names.Add(key);
            if (character.Id > 0)
            {
                _ids.Add(character.Id);
            }
            else
            {
                _namesWithoutId.Add(key);
            }
        }
    }

    //a character's name with accents and case spelled one way
    public static string Name(string name) => name.Trim().Normalize().ToLowerInvariant();

    //realm and name; the slash between them is in neither, so no other split of the same letters gives the same key
    public static string Key(string realm, string name)
        => LfgCharacterService.Slug(realm).Replace('/', '_') + "/" + Name(name).Replace('/', '_');

    public bool Contains(long id, string realm, string name)
    {
        if (id > 0)
        {
            //the name can have belonged to someone else before
            return _ids.Contains(id) || _namesWithoutId.Contains(Key(realm, name));
        }
        return _names.Contains(Key(realm, name));
    }

    //the alts a visitor may see: none on a hidden character, and no hidden ones on the others
    public List<CharacterIdentity> Visible(AltAccount account, string realm, string name)
    {
        if (Contains(account.SelfId, realm, name))
        {
            return [];
        }
        var visible = account.Alts.Where(a => !Contains(a.Id, a.Realm, a.Name)).ToList();
        //it isn't known which of the account's characters this is, so it can be the hidden one
        if (account.SelfId == 0 && visible.Count < account.Alts.Count)
        {
            return [];
        }
        return visible;
    }

    //the cutoff popup without the accounts, and with hidden characters standing on their own.
    //A copy, as requests that come in together share the detail
    public EstimateDetail Visible(EstimateDetail detail)
    {
        var estimate = detail.Estimate;
        if (estimate != null)
        {
            estimate = estimate with { Inside = Visible(estimate.Inside) };
        }
        return new EstimateDetail { Estimate = estimate, History = detail.History, QualifiedAtCutoff = Visible(detail.QualifiedAtCutoff) };
    }

    private List<EstimateInsideEntry> Visible(List<EstimateInsideEntry> entries)
    {
        //the highest character of each account that isn't hidden is the one its alts name
        var mains = new Dictionary<string, string>();
        var visible = new List<EstimateInsideEntry>();
        foreach (var entry in entries)
        {
            var mainName = "";
            if (!Contains(entry.CharacterId, entry.Realm, entry.Name) && !mains.TryAdd(entry.Account, entry.Name))
            {
                mainName = mains[entry.Account];
            }
            visible.Add(entry with { Account = "", IsAlt = mainName != "", MainName = mainName });
        }
        return visible;
    }
}
