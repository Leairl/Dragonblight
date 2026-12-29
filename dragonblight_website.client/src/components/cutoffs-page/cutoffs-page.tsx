import { CSSProperties, FC, useEffect, useState } from "react";
import { useNavigate, useParams } from "react-router";
import { SegmentedControl, Skeleton } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import { SoloSpecIcon } from "../../helpers/solo-bracket-specs";
import { TitleColors, cleanTitle } from "../../helpers/ratingTierHelper";
import "../ladder-controls/ladder-page.css";
import "./cutoffs-page.css";
import { ClassColor } from "../../helpers/classColorHelper";
import ClassFilter, { all_classes, ladderFilter } from "../class-filter/class-filter";
import { RegionFlag } from "../ladder-controls/ladder-controls";
import EstimateDialog from "../cutoffs/estimate-dialog";
import { brackets, getFlavor } from "../../helpers/game-flavor";

//Blizzard's bracket types as the headings read them; a type not listed shows as Blizzard sends it
const bracketNames: Record<string, string> = {
  ARENA_2v2: "2v2",
  ARENA_3v3: "3v3",
  ARENA_5v5: "5v5",
  BATTLEGROUNDS: "Rated Battlegrounds",
  SHUFFLE: "Solo Shuffle",
  BLITZ: "Blitz",
};

//a cutoff as the page shows it: a reward, with the other faction's title folded in when Blizzard lists it twice
interface CutoffRow {
  reward: Dragonblight.PvpSeasonRewardWithRank;
  titles: string[];
}


//where a bracket's card goes on the page, in bracketNames' order rather than the order Blizzard sends them
function bracketPosition(type: string): number {
  const position = Object.keys(bracketNames).indexOf(type);
  if (position == -1) {
    return Object.keys(bracketNames).length;
  }
  return position;
}

//the ladder a bracket's rewards are earned on, the same names the server saves estimates under
function bracketLadder(type: string): string {
  return type.replace("ARENA_", "").replace("BATTLEGROUNDS", "rbg");
}

//RBG lists one title per faction, and only the faction differs: "Hero of the Alliance: Venomous"
function rowTitle(row: CutoffRow): string {
  const alliance = row.titles.find((t) => t.startsWith("Hero of the Alliance"));
  const hasHorde = row.titles.some((t) => t.startsWith("Hero of the Horde"));
  if (alliance != undefined && hasHorde) {
    return "Hero of the Alliance / Horde" + alliance.slice("Hero of the Alliance".length);
  }
  return row.titles.join(" / ");
}

//MoP's titles from the top one down. Their cutoffs can tie early in a season, so those can't give the order
const titleOrder = [" Gladiator", "Hero of the", "Gladiator", "Duelist", "Rival", "Challenger"];
function titlePosition(row: CutoffRow): number {
  const position = titleOrder.findIndex((title) => row.titles[0].includes(title));
  if (position == -1) {
    return titleOrder.length;
  }
  return position;
}

//"Gladiator (3v3)" without the bracket, which stands beside the list
function listTitle(row: CutoffRow): string {
  return rowTitle(row).replace(/ \(\dv\d\)/g, "");
}

//the season's title icon: red for a rank 1 arena title, blue for Gladiator, purple for RBG and Shuffle, green for Blitz.
//"" for a bracket that has none
function titleIcon(type: string, season: string | undefined, title: string): string {
  if (season == undefined) {
    return "";
  }
  const seasonSlug = season.toLowerCase().split(" ").join("-");
  //only MoP has a cutoff for Gladiator itself, "Gladiator (3v3)", under its rank 1 title
  if (type.startsWith("ARENA_") && title.startsWith("Gladiator")) {
    return `/ArenaAchievementIcons/glad-${seasonSlug}.png`;
  }
  if (type.startsWith("ARENA_")) {
    return `/ArenaAchievementIcons/r1-${seasonSlug}.png`;
  }
  if (type == "BATTLEGROUNDS") {
    return `/ArenaAchievementIcons/rbg-${seasonSlug}.png`;
  }
  if (type == "SHUFFLE" || type == "BLITZ") {
    return `/ArenaAchievementIcons/${type.toLowerCase()}-${seasonSlug}.png`;
  }
  return "";
}

//a season whose icon hasn't been added yet goes without
function TitleIcon({ src }: { src: string }) {
  if (src == "") {
    return null;
  }
  return <img src={src} alt="" className="cutoff-icon" onError={(e) => { e.currentTarget.hidden = true; }} />;
}

//the season's icon beside a title in MoP's list. Only the rank 1 titles and Gladiator have one, the other rows keep
//its space so the names line up
function RowIcon({ type, season, title }: { type: string; season: string | undefined; title: string }) {
  const hasIcon = type.startsWith("ARENA_") && title.includes("Gladiator");
  return (
    <span className="cutoff-row-icon">
      {hasIcon && <TitleIcon src={titleIcon(type, season, title)} />}
    </span>
  );
}

//how far a cutoff moved in the past day; nothing when it didn't, or when that isn't known
function CutoffChange({ change }: { change?: number }) {
  if (!change) {
    return null;
  }
  if (change > 0) {
    return <span className="cutoff-change up">+{change} (24h)</span>;
  }
  return <span className="cutoff-change down">{change} (24h)</span>;
}

const arenaTitles = ["Grievous Gladiator", "Gladiator", "Duelist", "Rival", "Challenger"];
const titleSkeletons = [
  { name: "2v2", className: "", titles: arenaTitles },
  { name: "3v3", className: "", titles: arenaTitles },
  { name: "5v5", className: "", titles: arenaTitles },
  { name: "RBG", className: "no-icons", titles: ["Hero of the Faction", "Duelist", "Rival", "Challenger"] },
];

//MoP's list while it loads. Its hidden words are as long as the real ones, so the rows get their real height
function TitleListSkeleton() {
  return (
    <div className="cutoff-titles">
      {titleSkeletons.map((section) => (
        <section key={section.name} className={section.className}>
          <h2><Skeleton>{section.name}</Skeleton></h2>
          <ul>
            {section.titles.map((title) => (
              <li key={title}>
                <span className="cutoff-row-icon" />
                <span className="cutoff-tier-title"><Skeleton>{title}</Skeleton></span>
                <span />
                <span className="cutoff-value"><span className="cutoff-rating-glow"><Skeleton>2400</Skeleton></span></span>
                <span className="cutoff-ranks"><Skeleton>1 - 200</Skeleton></span>
              </li>
            ))}
          </ul>
        </section>
      ))}
    </div>
  );
}

//Placeholder cards while the cutoffs load, shaped like the ones they stand in for
function BracketsSkeleton() {
  return (
    <div className="cutoff-brackets">
      {[0, 1].map((card) => (
        <section key={card} className="cutoff-bracket single">
          <Skeleton className="cutoff-icon" />
          <div><Skeleton width="200px" height="24px" maxWidth="100%" /></div>
          {/* blank, so the card keeps its height on a phone */}
          <div className="cutoff-value">&nbsp;</div>
        </section>
      ))}
    </div>
  );
}

function SpecsSkeleton() {
  return (
    <>
      {Array.from({ length: 40 }, (_, row) => (
        <tr key={row}>
          <td className="cutoff-spec"><Skeleton>Restoration Druid</Skeleton></td>
          <td><span className="cutoff-rating-glow"><Skeleton>2400</Skeleton></span></td>
          <td><Skeleton>1 - 12</Skeleton></td>
        </tr>
      ))}
    </>
  );
}

const CutoffsPage: FC = () => {
  const { URLregion } = useParams();
  const region = URLregion ?? "us";
  const navigate = useNavigate();
  const [rewards, setRewards] = useState<Dragonblight.PvpSeasonRewardWithRank[]>([]);
  //spec id -> class name, which a reward doesn't carry but the spec icon needs
  const [specClass, setSpecClass] = useState<Map<number, string>>(new Map());
  //"shuffle:spec id" -> that spec's ladder, which is what an estimate is saved under
  const [specLadders, setSpecLadders] = useState<Map<string, string>>(new Map());
  const [estimates, setEstimates] = useState<Dragonblight.EstimatedCutoff[]>([]);
  const [selectedClasses, setSelectedClasses] = useState<string[]>([all_classes]);
  const [selectedSpecs, setSelectedSpecs] = useState<string[]>([]);
  //the region whose rewards have arrived, so switching regions shows the skeleton again until the new ones do
  const [loadedRegion, setLoadedRegion] = useState<string>();
  const loading = loadedRegion !== region;

  useEffect(() => {
    //an answer for the region just left must not land on this one
    let cancelled = false;
    setEstimates([]);
    const client = new Dragonblight.PvpLeaderboardClient();
    client.getPvPRewards(region)
      .catch(() => [])
      .then((r) => {
        if (!cancelled) {
          setRewards(r ?? []);
          setLoadedRegion(region);
        }
      });
    //the ratings still show without an estimate, they just can't be opened
    client.getEstimatedCutoffs(region)
      .catch(() => [])
      .then((e) => {
        if (!cancelled) {
          setEstimates(e ?? []);
        }
      });
    //without the ladders the specs show without their icon and class
    client.getLadderBrackets(region)
      .catch(() => [])
      .then((ladders) => {
        if (cancelled) {
          return;
        }
        const perSpec = (ladders ?? []).filter((ladder) => ladder.specId != null);
        setSpecClass(new Map(perSpec.map((ladder) => [ladder.specId!, ladder.className ?? ""] as [number, string])));
        setSpecLadders(new Map(perSpec.map((ladder) => [`${ladder.ladder}:${ladder.specId}`, ladder.slug] as [string, string])));
      });
    return () => {
      cancelled = true;
    };
  }, [region]);

  //only Shuffle and Blitz have per spec cutoffs, and MoP has neither
  const hasSoloLadders = brackets().includes("shuffle");
  //MoP has a cutoff for every title, so its brackets are lists instead of cards
  const isClassic = getFlavor() === "classic";

  //bracket type -> its rows
  const tables = new Map<string, CutoffRow[]>();
  for (const reward of rewards) {
    const type = reward.bracket?.type ?? "";
    const rows = tables.get(type) ?? [];
    const title = cleanTitle(reward.achievement?.name);
    //Blitz and RBG list each reward once per faction with the same cutoff: Marshal and Warlord share a row
    const twin = rows.find((row) =>
      // checking the one we are on vs the one we already saved in tables
      row.reward.specialization?.id === reward.specialization?.id &&
      row.reward.rating_cutoff === reward.rating_cutoff &&
      //MoP lists every title once, and two of them can have the same cutoff
      !isClassic);
    // pushes it on the same row because row is reading from rows which is reading the previously saved list
    if (twin) {
      if (!twin.titles.includes(title)) twin.titles.push(title);
    } else {
      rows.push({ reward, titles: [title] });
    }
    tables.set(type, rows);
  }
  //only the 3v3 title names its season: "Venomous Gladiator: Midnight Season 2", or "Grievous Gladiator: Season 14 (3v3)" in MoP
  const season = rewards.find((reward) => reward.bracket?.type == "ARENA_3v3")?.achievement?.name?.split(": ")[1]?.split(" (")[0];
  const soloTypes = ["SHUFFLE", "BLITZ"];
  //spec id -> that spec's Shuffle and Blitz rows, so both tables list the same specs in the same order
  const soloSpecs = new Map<number, { shuffle?: CutoffRow; blitz?: CutoffRow }>();
  for (const row of tables.get("SHUFFLE") ?? []) {
    soloSpecs.set(row.reward.specialization?.id ?? 0, { shuffle: row });
  }
  for (const row of tables.get("BLITZ") ?? []) {
    const id = row.reward.specialization?.id ?? 0;
    //keeps the Shuffle half if the spec already has one
    soloSpecs.set(id, { ...soloSpecs.get(id), blitz: row });
  }
  //by class, and by name within a class
  function specName(solo: { shuffle?: CutoffRow; blitz?: CutoffRow }): string {
    //either half carries the spec's name; a spec might only have one
    return (solo.shuffle ?? solo.blitz)?.reward.specialization?.name ?? "";
  }
  const soloSorted = [...soloSpecs].sort(([a, soloA], [b, soloB]) =>
    (specClass.get(a) ?? "").localeCompare(specClass.get(b) ?? "")
    || specName(soloA).localeCompare(specName(soloB)));
  //only the picked classes and specs; the titles above them still read from every spec
  let soloShown = soloSorted;
  if (!selectedClasses.includes(all_classes)) {
    const picked = ladderFilter(selectedClasses, selectedSpecs);
    soloShown = soloSorted.filter(([specId, solo]) => {
      const className = specClass.get(specId) ?? "";
      return picked.includes(className) || picked.includes(`${className}:${specName(solo)}`);
    });
  }
  //every spec in a bracket earns the same title, so it is shown once above its table
  const shuffleTitle = soloSorted.find(([, s]) => s.shuffle)?.[1].shuffle?.titles[0];
  const blitzTitle = soloSorted.find(([, s]) => s.blitz)?.[1].blitz?.titles.join(" / ");

  //Glows in the title's color, and opens the ladder's original and estimated cutoffs when it has any.
  //An estimate keeps the cutoff from its last sync, so it can be behind a reward Blizzard has since
  //moved, which is why the achievement counts as a match too.
  function ratingCell(ladder: string | undefined, row: CutoffRow, earnedIn: string) {
    const color = TitleColors(row.titles[0]) ?? "";
    //several of MoP's titles can share a cutoff, so there only the achievement tells them apart
    const estimate = estimates.find((e) => e.bracket == ladder
      && (e.achievementId == row.reward.achievement?.id || (!isClassic && e.ratingCutoff == row.reward.rating_cutoff)));
    if (estimate == undefined) {
      return <span className={"cutoff-rating-glow " + color}>{row.reward.rating_cutoff}</span>;
    }
    const type = row.reward.bracket?.type ?? "";
    let icon = titleIcon(type, season, row.titles[0]);
    if (isClassic && type == "BATTLEGROUNDS") {
      icon = "";
    }
    return (
      <EstimateDialog
        region={region}
        title={rowTitle(row)}
        icon={icon}
        subtitle={earnedIn}
        estimate={estimate}
        trigger={
          <button type="button" className={"cutoff-rating-glow cutoff-rating-open " + color}>
            {row.reward.rating_cutoff}
          </button>
        }
      />
    );
  }

  //the title's icon, the bracket with the ranks that earn it over the title, and the rating
  function singleTitleCard(type: string, row: CutoffRow) {
    const icon = titleIcon(type, season, row.titles[0]);
    let bracketName = bracketNames[type] ?? type;
    let title = rowTitle(row);
    if (type == "BATTLEGROUNDS") {
      bracketName = "RBG";
      title = bracketNames[type];
    }
    return (
      <section key={type} className="cutoff-bracket single">
        <TitleIcon src={icon} />
        <div>
          <div className="cutoff-bracket-head">
            <h2 className="cutoff-bracket-name">{bracketName}</h2>
            <span className="cutoff-ranks">1 - {row.reward.rank}</span>
          </div>
          <div className={"cutoff-tier-title " + TitleColors(row.titles[0])}>{title}</div>
        </div>
        <div className="cutoff-value">{ratingCell(bracketLadder(type), row, bracketNames[type] ?? type)}</div>
      </section>
    );
  }

  function bracketCard(type: string, rows: CutoffRow[]) {
    const sorted = [...rows].sort((a, b) => b.reward.rating_cutoff - a.reward.rating_cutoff);
    if (sorted.length == 1) {
      return singleTitleCard(type, sorted[0]);
    }
    return (
      <section key={type} className="cutoff-bracket">
        <h2 className="cutoff-bracket-name">{bracketNames[type] ?? type}</h2>
        {sorted.map((row) => (
          <div key={`${row.reward.rating_cutoff}-${row.titles[0]}`} className="cutoff-tier-row">
            <span className={"cutoff-tier-title " + TitleColors(row.titles[0])}>{rowTitle(row)}</span>
            <span className="cutoff-value">{ratingCell(bracketLadder(type), row, bracketNames[type] ?? type)}</span>
            <span className="cutoff-ranks">1 - {row.reward.rank}</span>
          </div>
        ))}
      </section>
    );
  }

  //a MoP bracket: its name on the left, and its titles beside it from the top one down
  function titleList(type: string, rows: CutoffRow[]) {
    const sorted = [...rows].sort((a, b) => titlePosition(a) - titlePosition(b));
    let name = bracketNames[type] ?? type;
    if (type == "BATTLEGROUNDS") {
      name = "RBG";
    }
    let className = "";
    if (!type.startsWith("ARENA_")) {
      className = "no-icons";
    }
    return (
      <section key={type} className={className}>
        <h2>{name}</h2>
        <ul>
          {sorted.map((row) => (
            <li key={row.titles[0]}>
              <RowIcon type={type} season={season} title={row.titles[0]} />
              <span className={"cutoff-tier-title " + TitleColors(row.titles[0])}>{listTitle(row)}</span>
              <CutoffChange change={row.reward.cutoff_change} />
              <span className="cutoff-value">{ratingCell(bracketLadder(type), row, bracketNames[type] ?? type)}</span>
              <span className="cutoff-ranks">1 - {row.reward.rank}</span>
            </li>
          ))}
        </ul>
      </section>
    );
  }

  function specRow(ladder: "shuffle" | "blitz", specId: number, solo: { shuffle?: CutoffRow; blitz?: CutoffRow }) {
    const name = specName(solo);
    const className = specClass.get(specId) ?? "";
    const row = solo[ladder];
    return (
      <tr key={specId}>
        <td className="cutoff-spec" style={{ "--class-color": ClassColor.get(className) } as CSSProperties}>
          <span className="cutoff-spec-name">
            {name && className && (
              <img src={SoloSpecIcon({ slug: "", className, specName: name, specId })} alt="" />
            )}
            <span>{name} {className}</span>
          </span>
        </td>
        <td>
          {row && ratingCell(specLadders.get(`${ladder}:${specId}`), row, `${name} ${className}`)}
          {!row && "–"}
        </td>
        <td className="cutoff-spec-ranks">{row && `1 - ${row.reward.rank}`}</td>
      </tr>
    );
  }

  //one ladder's specs, under its icon and the title they all earn
  function specTable(ladder: "shuffle" | "blitz", name: string, title: string | undefined) {
    if (!loading && title == undefined) {
      return null;
    }
    return (
      <section className="cutoff-specs">
        <header className="cutoff-specs-head">
          {loading && <Skeleton width="200px" height="24px" />}
          {!loading && <TitleIcon src={titleIcon(ladder.toUpperCase(), season, title ?? "")} />}
          {!loading && (
            <div>
              <h2>{name}</h2>
              <div className={TitleColors(title ?? "")}>{title}</div>
            </div>
          )}
        </header>
        <table className="cutoff-spec-table">
          <thead>
            <tr>
              <th className="cutoff-spec">Spec</th>
              <th>Cutoff</th>
              <th>Ranks</th>
            </tr>
          </thead>
          <tbody>
            {loading && <SpecsSkeleton />}
            {!loading && soloShown.map(([specId, solo]) => specRow(ladder, specId, solo))}
          </tbody>
        </table>
      </section>
    );
  }

  const bracketCards = [...tables]
    .filter(([type]) => !soloTypes.includes(type))
    .sort(([a], [b]) => bracketPosition(a) - bracketPosition(b));

  //MoP's regions are plain flags, like on the ladder pages
  let headerClass = "cutoffs-header";
  let regionsClass = "slider-border w-[100px]";
  if (isClassic) {
    headerClass = "cutoffs-header ladder-bar";
    regionsClass = "";
  }

  return (
    <div className="ladder-page cutoffs-page">
      <header className={headerClass}>
        <h1 className="sr-only">Cutoffs</h1>
        <div className="toolbar-right">
          <SegmentedControl.Root className={regionsClass} value={region}>
            <SegmentedControl.Item value="us" onClick={() => navigate("/cutoffs/us", { replace: true })}><RegionFlag region="us" /></SegmentedControl.Item>
            <SegmentedControl.Item value="eu" onClick={() => navigate("/cutoffs/eu", { replace: true })}><RegionFlag region="eu" /></SegmentedControl.Item>
          </SegmentedControl.Root>
        </div>
      </header>

      {loading && isClassic && <TitleListSkeleton />}
      {loading && !isClassic && <BracketsSkeleton />}
      {!loading && isClassic && bracketCards.length > 0 && (
        <div className="cutoff-titles">
          {bracketCards.map(([type, rows]) => titleList(type, rows))}
        </div>
      )}
      {!loading && !isClassic && bracketCards.length > 0 && (
        <div className="cutoff-brackets">
          {bracketCards.map(([type, rows]) => bracketCard(type, rows))}
        </div>
      )}
      {!loading && rewards.length == 0 && <p className="cutoffs-empty">No cutoffs yet</p>}

      {hasSoloLadders && (loading || soloSorted.length > 0) && (
        <>
          <ClassFilter region={region} loading={loading} onChange={(classes, specs) => {
            setSelectedClasses(classes);
            setSelectedSpecs(specs);
          }} />
          <div className="cutoff-spec-tables">
            {specTable("shuffle", "Shuffle", shuffleTitle)}
            {specTable("blitz", "Blitz", blitzTitle)}
          </div>
        </>
      )}
    </div>
  );
};

export default CutoffsPage;
