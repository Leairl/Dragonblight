import { useState } from "react";
import { Link } from "react-router";
import { Dragonblight } from "../../clients/Dragonblight";
import { ClassColor } from "../../helpers/classColorHelper";
import { classIcon } from "../../helpers/classIconHelper";
import { raceIcon, specIcon } from "../../helpers/forever-names";
import { bracketLabels } from "../../helpers/solo-bracket-specs";
import { useMediaQuery } from "../../helpers/useMediaQuery";
import { LadderPagination } from "../ladder-controls/ladder-controls";
import { formatNumber, guildBrackets, GuildFilter, GuildSpec, profilePath } from "./guild-helpers";

const pageSize = 25;

//a member as the tabs show them, from a retail, MoP Classic or Forever roster
export interface GuildMember {
  //their profile, which is also what tells two members apart
  path: string;
  name: string;
  rank: number;
  level: number;
  className: string;
  raceName: string;
  //"" or missing when it isn't known
  specName?: string;
  ratings?: Dragonblight.GuildMemberRating[];
}

function sameSpec(a: GuildSpec, className: string, specName: string | undefined): boolean {
  return a.className === className && a.specName === specName;
}

function isShown(member: GuildMember, filter: GuildFilter): boolean {
  if (filter.classes.length === 0) {
    return true;
  }
  if (!filter.classes.includes(member.className)) {
    return false;
  }
  const specs = filter.specs.filter((spec) => spec.className === member.className);
  return specs.length === 0 || specs.some((spec) => sameSpec(spec, member.className, member.specName));
}

//the darker class colors, lightened enough to read on the page's background
const lighterClasses: Record<string, number> = {
  "Death Knight": 34,
  "Demon Hunter": 36,
  Shaman: 32,
  Evoker: 24,
  Warlock: 8,
};

function classTextColor(className: string): string {
  const color = ClassColor.get(className) ?? "#ffffff";
  const lighter = lighterClasses[className];
  if (lighter === undefined) {
    return color;
  }
  return `color-mix(in oklab, ${color}, #fff ${lighter}%)`;
}

function showUnknownIcon(e: React.SyntheticEvent<HTMLImageElement>) {
  if (!e.currentTarget.src.endsWith("/unknown.png")) {
    e.currentTarget.src = "/unknown.png";
  }
}

function RaceIcon(props: { raceName: string; size: number }) {
  let source = raceIcon(props.raceName);
  //the one race whose file kept a space in its name
  if (props.raceName === "Dark Iron Dwarf") {
    source = "/RaceIcons/darkiron dwarf-m.png";
  }
  return <img src={source} alt="" width={props.size} height={props.size} onError={showUnknownIcon} />;
}

function ClassIcon(props: { className: string; size: number }) {
  return <img src={classIcon(props.className)} alt="" width={props.size} height={props.size} onError={showUnknownIcon} />;
}

function SpecIcon(props: { specName: string; className: string; size: number }) {
  return <img src={specIcon(props.specName, props.className)} alt="" width={props.size} height={props.size} onError={showUnknownIcon} />;
}

//Blizzard's API gives rank numbers only, not the guild's own rank names
function rankLabel(rank: number): string {
  if (rank === 0) {
    return "Guild Master";
  }
  return `Rank ${rank}`;
}

//the title color a rating has reached on its own ladder, "" below the season's cutoff
type CutoffClass = (ladder: string, rating: number, className: string) => string;

//"rank", "level", "name", "best" or a bracket. The same header again reverses it
interface SortChoice {
  column: string;
  ascending: boolean;
}

//the member's highest rating in a bracket, since a Shuffle or Blitz player can be on several specs' ladders
function bracketRating(member: GuildMember, bracket: string): Dragonblight.GuildMemberRating | undefined {
  let highest: Dragonblight.GuildMemberRating | undefined = undefined;
  for (const rating of member.ratings ?? []) {
    if (rating.bracket === bracket && (highest === undefined || rating.rating > highest.rating)) {
      highest = rating;
    }
  }
  return highest;
}

//the member's highest rating of the brackets shown
function bestRating(member: GuildMember): Dragonblight.GuildMemberRating | undefined {
  let best: Dragonblight.GuildMemberRating | undefined = undefined;
  for (const bracket of guildBrackets()) {
    const rating = bracketRating(member, bracket);
    if (rating !== undefined && (best === undefined || rating.rating > best.rating)) {
      best = rating;
    }
  }
  return best;
}

function sortValue(member: GuildMember, column: string): number | undefined {
  if (column === "rank") {
    return member.rank;
  }
  if (column === "level") {
    return member.level;
  }
  if (column === "best") {
    return bestRating(member)?.rating;
  }
  return bracketRating(member, column)?.rating;
}

//orders the whole roster before it's split into pages. Members with no rating come last either way,
//and ties go by rank, then level, then name
function sortMembers(members: GuildMember[], sort: SortChoice): GuildMember[] {
  let direction = -1;
  if (sort.ascending) {
    direction = 1;
  }
  const rows = members.map((member) => ({ member, value: sortValue(member, sort.column) }));
  rows.sort((a, b) => {
    if (sort.column === "name") {
      return a.member.name.localeCompare(b.member.name) * direction;
    }
    if (a.value !== undefined && b.value === undefined) {
      return -1;
    }
    if (a.value === undefined && b.value !== undefined) {
      return 1;
    }
    if (a.value !== undefined && b.value !== undefined && a.value !== b.value) {
      return (a.value - b.value) * direction;
    }
    if (a.member.rank !== b.member.rank) {
      return a.member.rank - b.member.rank;
    }
    if (a.member.level !== b.member.level) {
      return b.member.level - a.member.level;
    }
    return a.member.name.localeCompare(b.member.name);
  });
  return rows.map((row) => row.member);
}

//how many members each value has, most first
function countBy(members: GuildMember[], key: (member: GuildMember) => string): [string, number][] {
  const counts = new Map<string, number>();
  for (const member of members) {
    counts.set(key(member), (counts.get(key(member)) ?? 0) + 1);
  }
  return [...counts.entries()].sort((a, b) => b[1] - a[1]);
}

function SortButton(props: { label: string; column: string; sort: SortChoice; onSort: (column: string) => void }) {
  const active = props.sort.column === props.column;
  let arrow = "▾";
  if (props.sort.ascending) {
    arrow = "▴";
  }
  return (
    <button type="button" className="guild-sort" data-column={props.column} aria-pressed={active} onClick={() => props.onSort(props.column)}>
      {props.label}
      {active && <span className="guild-sort-arrow" aria-hidden>{arrow}</span>}
    </button>
  );
}

function RatingValue(props: { rating: Dragonblight.GuildMemberRating; className: string; cutoffClass?: CutoffClass }) {
  let className = "guild-rating";
  const cutoff = props.cutoffClass?.(props.rating.ladder, props.rating.rating, props.className);
  if (cutoff) {
    className += " over-cutoff " + cutoff;
  }
  return <span className={className}>{formatNumber(props.rating.rating)}</span>;
}

interface GuildMembersProps {
  members: GuildMember[];
  //only a guild with ratings has cutoffs
  cutoffClass?: CutoffClass;
  //picked here or on the Composition tab
  filter: GuildFilter;
  onFilter: (filter: GuildFilter) => void;
}

//The Members tab: the class and spec filter, then the roster in pages, a table that turns into a list on a phone
export function GuildMembers(props: GuildMembersProps) {
  const isPhone = useMediaQuery("(max-width: 900px)");
  //a guild with nobody rated has no rating columns, and opens on its ranks
  const hasRated = props.members.some((member) => bestRating(member) !== undefined);
  const [sort, setSort] = useState<SortChoice>(() => {
    if (hasRated) {
      return { column: "best", ascending: false };
    }
    return { column: "rank", ascending: true };
  });
  const [page, setPage] = useState(0);

  let shownBrackets: string[] = [];
  if (hasRated) {
    shownBrackets = guildBrackets();
  }
  const hasSpecs = props.members.some((member) => member.specName);
  const { classes, specs } = props.filter;
  const filtered = props.members.filter((member) => isShown(member, props.filter));
  const classCounts = countBy(props.members, (member) => member.className);
  //the picked classes in the row's order, each with the specs its members have
  const classSpecs = classCounts.filter(([className]) => classes.includes(className)).map(([className]) => ({
    className,
    index: classCounts.findIndex(([name]) => name === className),
    specs: countBy(props.members.filter((member) => member.className === className && member.specName), (member) => member.specName ?? ""),
  })).filter((picked) => picked.specs.length > 0);
  const sorted = sortMembers(filtered, sort);
  const totalPages = Math.max(1, Math.ceil(sorted.length / pageSize));
  const currentPage = Math.min(page, totalPages - 1);
  const shown = sorted.slice(currentPage * pageSize, (currentPage + 1) * pageSize);

  function changeSort(column: string) {
    if (sort.column === column) {
      setSort({ column, ascending: !sort.ascending });
    } else {
      setSort({ column, ascending: column === "rank" || column === "name" });
    }
    setPage(0);
  }

  //a class or spec joins the ones already picked, and leaves them when it is picked again
  function changeClass(className: string) {
    if (classes.includes(className)) {
      props.onFilter({ classes: classes.filter((name) => name !== className), specs: specs.filter((spec) => spec.className !== className) });
    } else {
      props.onFilter({ classes: [...classes, className], specs });
    }
    setPage(0);
  }

  function isPicked(className: string, specName: string): boolean {
    return specs.some((spec) => sameSpec(spec, className, specName));
  }

  function changeSpec(className: string, specName: string) {
    if (isPicked(className, specName)) {
      props.onFilter({ classes, specs: specs.filter((spec) => !sameSpec(spec, className, specName)) });
    } else {
      props.onFilter({ classes, specs: [...specs, { className, specName }] });
    }
    setPage(0);
  }

  function changePage(newPage: number) {
    setPage(newPage);
    window.scrollTo(0, 0);
  }

  function ariaSort(column: string): "ascending" | "descending" | undefined {
    if (sort.column !== column) {
      return undefined;
    }
    if (sort.ascending) {
      return "ascending";
    }
    return "descending";
  }

  //one class has its specs under it; several classes' rows start together at the left
  function specsPosition(index: number): React.CSSProperties {
    if (classSpecs.length > 1) {
      return { "--guild-before": 0, "--guild-after": 1 } as React.CSSProperties;
    }
    return { "--guild-before": index, "--guild-after": classCounts.length - 1 - index } as React.CSSProperties;
  }

  function dimmed(isDimmed: boolean): string | undefined {
    if (isDimmed) {
      return "dimmed";
    }
    return undefined;
  }

  let tableClass = "guild-table";
  if (hasSpecs) {
    tableClass += " with-specs";
  }
  if (hasRated) {
    tableClass += " with-ratings";
  }
  //MoP Classic has no Shuffle or Blitz, and its races have short names
  if (shownBrackets.length === 4) {
    tableClass += " four-brackets";
  }

  return (
    <>
      <div className="guild-filter">
        <div className="guild-picker" style={{ "--guild-classes": classCounts.length } as React.CSSProperties}>
          <div className="guild-classes" role="group" aria-label="Class">
            {classCounts.map(([className, count]) => (
              <button
                key={className}
                className={dimmed(classes.length > 0 && !classes.includes(className))}
                type="button"
                title={className}
                aria-label={`${className}, ${count}`}
                aria-pressed={classes.includes(className)}
                onClick={() => changeClass(className)}
              >
                <ClassIcon className={className} size={38} />
                <span>{count}</span>
              </button>
            ))}
          </div>
          {classSpecs.map((picked) => (
            <div
              key={picked.className}
              className="guild-specs"
              role="group"
              aria-label={`${picked.className} specs`}
              style={specsPosition(picked.index)}
            >
              {picked.specs.map(([specName, count]) => (
                <button
                  key={specName}
                  type="button"
                  aria-label={`${specName} ${picked.className}, ${count}`}
                  aria-pressed={isPicked(picked.className, specName)}
                  className={dimmed(specs.some((spec) => spec.className === picked.className) && !isPicked(picked.className, specName))}
                  onClick={() => changeSpec(picked.className, specName)}
                >
                  <SpecIcon specName={specName} className={picked.className} size={24} />
                  <span className="guild-spec-name">{specName}</span>
                  <span>{count}</span>
                </button>
              ))}
            </div>
          ))}
        </div>
        {hasRated && !isPhone && <SortButton label="Best rating" column="best" sort={sort} onSort={changeSort} />}
      </div>

      {isPhone && (
        <>
          <div className="guild-list-sort">
            <div>
              <SortButton label="Name" column="name" sort={sort} onSort={changeSort} />
              <SortButton label="Rank" column="rank" sort={sort} onSort={changeSort} />
              <SortButton label="Level" column="level" sort={sort} onSort={changeSort} />
              {hasRated && <SortButton label="Best rating" column="best" sort={sort} onSort={changeSort} />}
            </div>
            {hasRated && (
              <div>
                {shownBrackets.map((bracket) => (
                  <SortButton key={bracket} label={bracketLabels[bracket]} column={bracket} sort={sort} onSort={changeSort} />
                ))}
              </div>
            )}
          </div>
          <ul className="guild-list">
            {shown.map((member) => {
              const best = bestRating(member);
              return (
                <li key={member.path}>
                  <Link to={member.path} className="guild-member">
                    <ClassIcon className={member.className} size={30} />
                    <span>
                      <span className="guild-member-name" style={{ color: classTextColor(member.className) }}>{member.name}</span>
                      <small>
                        {rankLabel(member.rank)} · {member.level} {member.raceName}
                        {member.specName && ` · ${member.specName}`}
                      </small>
                    </span>
                  </Link>
                  {best && (
                    <p>
                      {shownBrackets.map((bracket) => {
                        const rating = bracketRating(member, bracket);
                        if (rating === undefined) {
                          return null;
                        }
                        return (
                          <span key={bracket}>
                            <small>{bracketLabels[bracket]}</small>
                            <RatingValue rating={rating} className={member.className} cutoffClass={props.cutoffClass} />
                          </span>
                        );
                      })}
                    </p>
                  )}
                </li>
              );
            })}
          </ul>
        </>
      )}

      {!isPhone && (
        <table className={tableClass}>
          <colgroup>
            <col className="guild-col-name" />
            <col className="guild-col-rank" />
            <col className="guild-col-level" />
            <col className="guild-col-race" />
            {hasSpecs && <col className="guild-col-spec" />}
            {shownBrackets.map((bracket) => <col key={bracket} className="guild-col-rating" />)}
          </colgroup>
          <thead>
            <tr>
              <th aria-sort={ariaSort("name")}><SortButton label="Name" column="name" sort={sort} onSort={changeSort} /></th>
              <th aria-sort={ariaSort("rank")}><SortButton label="Rank" column="rank" sort={sort} onSort={changeSort} /></th>
              <th aria-sort={ariaSort("level")}><SortButton label="Level" column="level" sort={sort} onSort={changeSort} /></th>
              <th className="guild-race-cell">Race</th>
              {hasSpecs && <th>Spec</th>}
              {shownBrackets.map((bracket) => (
                <th key={bracket} className="number" aria-sort={ariaSort(bracket)}>
                  <SortButton label={bracketLabels[bracket]} column={bracket} sort={sort} onSort={changeSort} />
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {shown.map((member) => {
              const best = bestRating(member);
              return (
                <tr key={member.path}>
                  <td>
                    <Link to={member.path} className="guild-member">
                      <ClassIcon className={member.className} size={30} />
                      <span className="guild-member-name" style={{ color: classTextColor(member.className) }}>{member.name}</span>
                    </Link>
                  </td>
                  <td>{rankLabel(member.rank)}</td>
                  <td>{member.level}</td>
                  <td className="guild-race-cell">
                    <span className="guild-race" title={member.raceName}>
                      <RaceIcon raceName={member.raceName} size={24} />
                      <span>{member.raceName}</span>
                    </span>
                  </td>
                  {hasSpecs && (
                    <td>
                      {member.specName && (
                        <span className="guild-race">
                          <SpecIcon specName={member.specName} className={member.className} size={24} />
                          <span>{member.specName}</span>
                        </span>
                      )}
                      {!member.specName && <span className="guild-no-rating">–</span>}
                    </td>
                  )}
                  {shownBrackets.map((bracket) => {
                    const rating = bracketRating(member, bracket);
                    return (
                      <td key={bracket} className="number">
                        {rating && <RatingValue rating={rating} className={member.className} cutoffClass={props.cutoffClass} />}
                        {!rating && best && <span className="guild-no-rating">–</span>}
                      </td>
                    );
                  })}
                </tr>
              );
            })}
          </tbody>
        </table>
      )}

      {totalPages > 1 && (
        <LadderPagination
          page={currentPage}
          onPageChange={changePage}
          size="compact"
          className="guild-pages"
          navClassName="flex justify-center"
          totalPages={totalPages}
        />
      )}
    </>
  );
}

//the brackets with a top ten, in the order they are shown
function rankedBrackets(): string[] {
  return guildBrackets().filter((bracket) => bracket !== "rbg");
}

//The Rankings tab: the guild's ten best players in each bracket
export function GuildBrackets(props: { score: Dragonblight.GuildScore | undefined; region: string; cutoffClass: CutoffClass }) {
  const names = rankedBrackets();
  return (
    <div className="guild-brackets" style={{ "--guild-brackets": names.length } as React.CSSProperties}>
      {names.map((name) => {
        const players = props.score?.brackets?.find((bracket) => bracket.bracket === name)?.players ?? [];
        return (
          <section key={name}>
            <h2>{bracketLabels[name]}</h2>
            {players.length === 0 && <p className="guild-empty">No rated players</p>}
            <ol>
              {players.map((player, index) => (
                <li key={player.realmSlug + "/" + player.name}>
                  <Link to={profilePath(props.region, player.realmSlug, player.name)}>
                    <span className="guild-place">{index + 1}</span>
                    <ClassIcon className={player.className} size={24} />
                    <span className="guild-member-name" style={{ color: classTextColor(player.className) }}>{player.name}</span>
                    <b className={props.cutoffClass(player.ladder, player.rating, player.className)}>{formatNumber(player.rating)}</b>
                  </Link>
                </li>
              ))}
            </ol>
          </section>
        );
      })}
    </div>
  );
}

//a bar's length against the longest one of its list
function barWidth(count: number, most: number): string {
  return `${((count / most) * 100).toFixed(1)}%`;
}

//The Composition tab: how many members there are of each class, rank, spec and race. A class or a spec opens its members
export function GuildMakeup(props: { members: GuildMember[]; onFilter: (filter: GuildFilter) => void }) {
  const classes = countBy(props.members, (member) => member.className);
  const ranks = countBy(props.members, (member) => String(member.rank));
  const mostInRank = ranks[0]?.[1] ?? 1;
  //two classes can have a spec of the same name
  const specs = countBy(props.members.filter((member) => member.specName), (member) => `${member.specName}|${member.className}`);
  ranks.sort((a, b) => Number(a[0]) - Number(b[0]));
  return (
    <div className="guild-makeup">
      <section>
        <h2>Classes</h2>
        <ul className="guild-bars">
          {classes.map(([className, count]) => (
            <li key={className}>
              <button type="button" onClick={() => props.onFilter({ classes: [className], specs: [] })}>
                <ClassIcon className={className} size={26} />
                <span>{className}</span>
                <i style={{ width: barWidth(count, classes[0][1]), background: classTextColor(className) }} />
                <b>{count}</b>
              </button>
            </li>
          ))}
        </ul>
      </section>
      <section>
        <h2>Ranks</h2>
        <ul className="guild-bars ranks">
          {ranks.map(([rank, count]) => (
            <li key={rank}>
              <div>
                <span>{rankLabel(Number(rank))}</span>
                <i style={{ width: barWidth(count, mostInRank) }} />
                <b>{count}</b>
              </div>
            </li>
          ))}
        </ul>
      </section>
      {specs.length > 0 && (
        <section className="guild-races">
          <h2>Specs</h2>
          <ul>
            {specs.map(([key, count]) => {
              const [specName, className] = key.split("|");
              return (
                <li key={key}>
                  <button type="button" onClick={() => props.onFilter({ classes: [className], specs: [{ className, specName }] })}>
                    <SpecIcon specName={specName} className={className} size={28} />
                    <span>{specName} {className}</span>
                    <b>{count}</b>
                  </button>
                </li>
              );
            })}
          </ul>
        </section>
      )}
      <section className="guild-races">
        <h2>Races</h2>
        <ul>
          {countBy(props.members, (member) => member.raceName).map(([raceName, count]) => (
            <li key={raceName}>
              <RaceIcon raceName={raceName} size={28} />
              <span>{raceName}</span>
              <b>{count}</b>
            </li>
          ))}
        </ul>
      </section>
    </div>
  );
}
