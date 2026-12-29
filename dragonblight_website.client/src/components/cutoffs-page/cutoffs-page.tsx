import { CSSProperties, FC, Fragment, useEffect, useState } from "react";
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
import { brackets } from "../../helpers/game-flavor";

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

//the season's title icon, red for 3v3 and purple for RBG. "" for a bracket that has none
function titleIcon(type: string, season: string | undefined): string {
  if (season == undefined) {
    return "";
  }
  const seasonSlug = season.toLowerCase().split(" ").join("-");
  if (type == "ARENA_3v3") {
    return `/ArenaAchievementIcons/r1-${seasonSlug}.png`;
  }
  if (type == "BATTLEGROUNDS") {
    return `/ArenaAchievementIcons/rbg-${seasonSlug}.png`;
  }
  return "";
}

//Placeholder cards while the cutoffs load, shaped like the ones they stand in for
function BracketsSkeleton() {
  return (
    <div className="cutoff-brackets">
      {[0, 1].map((card) => (
        <section key={card} className="cutoff-bracket single">
          <Skeleton width="50px" height="50px" />
          <div>
            <div className="cutoff-bracket-head"><Skeleton>Rated Battlegrounds</Skeleton></div>
            <div className="cutoff-tier-title"><Skeleton>Venomous Gladiator</Skeleton></div>
          </div>
          <div className="cutoff-value"><Skeleton>2400</Skeleton></div>
        </section>
      ))}
    </div>
  );
}

function SpecsSkeleton() {
  return (
    <>
      {Array.from({ length: 12 }, (_, row) => (
        <tr key={row}>
          <td className="cutoff-spec"><Skeleton>Restoration Druid</Skeleton></td>
          {["shuffle", "blitz"].map((ladder) => (
            <Fragment key={ladder}>
              <td className={`cutoff-spec-rating ${ladder}`}><Skeleton>2400</Skeleton></td>
              <td className={`cutoff-spec-ranks ${ladder}`}><Skeleton>1 - 12</Skeleton></td>
            </Fragment>
          ))}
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
    const client = new Dragonblight.PvpLeaderboardClient();
    client.getPvPRewards(region)
      .then((r) => setRewards(r ?? []))
      .catch(() => setRewards([]))
      .finally(() => setLoadedRegion(region));
    //the ratings still show without an estimate, they just can't be opened
    client.getEstimatedCutoffs(region).then((e) => setEstimates(e ?? [])).catch(() => setEstimates([]));
    client.getLadderBrackets(region).then((ladders) => {
      const perSpec = (ladders ?? []).filter((ladder) => ladder.specId != null);
      setSpecClass(new Map(perSpec.map((ladder) => [ladder.specId!, ladder.className ?? ""] as [number, string])));
      setSpecLadders(new Map(perSpec.map((ladder) => [`${ladder.ladder}:${ladder.specId}`, ladder.slug] as [string, string])));
    });
  }, [region]);

  //only Shuffle and Blitz have per spec cutoffs, and MoP has neither
  const hasSoloLadders = brackets().includes("shuffle");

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
      row.reward.rating_cutoff === reward.rating_cutoff);
    // pushes it on the same row because row is reading from rows which is reading the previously saved list
    if (twin) {
      if (!twin.titles.includes(title)) twin.titles.push(title);
    } else {
      rows.push({ reward, titles: [title] });
    }
    tables.set(type, rows);
  }
  //only the 3v3 title names its season: "Venomous Gladiator: Midnight Season 2"
  const season = rewards.find((reward) => reward.bracket?.type == "ARENA_3v3")?.achievement?.name?.split(": ")[1];
  const soloTypes = ["SHUFFLE", "BLITZ"];
  //spec id -> that spec's Shuffle and Blitz rows, so each spec gets one row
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
  //every spec in a bracket earns the same title, so it is shown once above the table
  const shuffleTitle = soloSorted.find(([, s]) => s.shuffle)?.[1].shuffle?.titles[0];
  const blitzTitle = soloSorted.find(([, s]) => s.blitz)?.[1].blitz?.titles.join(" / ");

  //Glows in the title's color, and opens the ladder's original and estimated cutoffs when it has any.
  //An estimate keeps the cutoff from its last sync, so it can be behind a reward Blizzard has since
  //moved, which is why the achievement counts as a match too.
  function ratingCell(ladder: string | undefined, row: CutoffRow) {
    const color = TitleColors(row.titles[0]) ?? "";
    const estimate = estimates.find((e) => e.bracket == ladder
      && (e.achievementId == row.reward.achievement?.id || e.ratingCutoff == row.reward.rating_cutoff));
    if (estimate == undefined) {
      return <span className={"cutoff-rating-glow " + color}>{row.reward.rating_cutoff}</span>;
    }
    return (
      <EstimateDialog
        region={region}
        title={rowTitle(row)}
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
    const icon = titleIcon(type, season);
    let bracketName = bracketNames[type] ?? type;
    let title = rowTitle(row);
    if (type == "BATTLEGROUNDS") {
      bracketName = "RBG";
      title = bracketNames[type];
    }
    return (
      <section key={type} className="cutoff-bracket single">
        {/* a season whose icon hasn't been added yet goes without */}
        {icon != "" && <img src={icon} alt="" className="cutoff-icon" onError={(e) => { e.currentTarget.hidden = true; }} />}
        <div>
          <div className="cutoff-bracket-head">
            <h2 className="cutoff-bracket-name">{bracketName}</h2>
            <span className="cutoff-ranks">1 - {row.reward.rank}</span>
          </div>
          <div className={"cutoff-tier-title " + TitleColors(row.titles[0])}>{title}</div>
        </div>
        <div className="cutoff-value">{ratingCell(bracketLadder(type), row)}</div>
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
            <span className="cutoff-value">{ratingCell(bracketLadder(type), row)}</span>
            <span className="cutoff-ranks">1 - {row.reward.rank}</span>
          </div>
        ))}
      </section>
    );
  }

  function specCells(ladder: string, specId: number, row: CutoffRow | undefined) {
    return (
      <>
        <td className={`cutoff-spec-rating ${ladder}`}>
          {row && ratingCell(specLadders.get(`${ladder}:${specId}`), row)}
          {!row && "–"}
        </td>
        <td className={`cutoff-spec-ranks ${ladder}`}>{row && `1 - ${row.reward.rank}`}</td>
      </>
    );
  }

  function specRow(specId: number, solo: { shuffle?: CutoffRow; blitz?: CutoffRow }) {
    const name = specName(solo);
    const className = specClass.get(specId) ?? "";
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
        {specCells("shuffle", specId, solo.shuffle)}
        {specCells("blitz", specId, solo.blitz)}
      </tr>
    );
  }

  const bracketCards = [...tables]
    .filter(([type]) => !soloTypes.includes(type))
    .sort(([a], [b]) => bracketPosition(a) - bracketPosition(b));

  return (
    <div className="ladder-page cutoffs-page">
      <header className="cutoffs-header">
        <h1 className="cutoffs-title">Cutoffs</h1>
        <SegmentedControl.Root className="cutoffs-region slider-border w-[100px]" value={region}>
          <SegmentedControl.Item value="us" onClick={() => navigate("/cutoffs/us", { replace: true })}><RegionFlag region="us" /></SegmentedControl.Item>
          <SegmentedControl.Item value="eu" onClick={() => navigate("/cutoffs/eu", { replace: true })}><RegionFlag region="eu" /></SegmentedControl.Item>
        </SegmentedControl.Root>
      </header>

      {loading && <BracketsSkeleton />}
      {!loading && bracketCards.length > 0 && (
        <div className="cutoff-brackets">
          {bracketCards.map(([type, rows]) => bracketCard(type, rows))}
        </div>
      )}
      {!loading && rewards.length == 0 && <p className="cutoffs-empty">No cutoffs yet</p>}

      {hasSoloLadders && (loading || soloSorted.length > 0) && (
        <>
          <ClassFilter region={region} onChange={(classes, specs) => {
            setSelectedClasses(classes);
            setSelectedSpecs(specs);
          }} />
          <section className="cutoff-specs">
            {!loading && (
              <div className="cutoff-spec-titles">
                {shuffleTitle && <span><b>Shuffle</b><span className={TitleColors(shuffleTitle)}>{shuffleTitle}</span></span>}
                {blitzTitle && <span><b>Blitz</b><span className={TitleColors(blitzTitle)}>{blitzTitle}</span></span>}
              </div>
            )}
            <table className="cutoff-spec-table">
              <thead>
                <tr>
                  <th className="cutoff-spec">Spec</th>
                  <th className="cutoff-spec-rating shuffle">Shuffle<span> Cutoff</span></th>
                  <th className="cutoff-spec-ranks shuffle">Shuffle Ranks</th>
                  <th className="cutoff-spec-rating blitz">Blitz<span> Cutoff</span></th>
                  <th className="cutoff-spec-ranks blitz">Blitz Ranks</th>
                </tr>
              </thead>
              <tbody>
                {loading && <SpecsSkeleton />}
                {!loading && soloShown.map(([specId, solo]) => specRow(specId, solo))}
              </tbody>
            </table>
          </section>
        </>
      )}
    </div>
  );
};

export default CutoffsPage;
