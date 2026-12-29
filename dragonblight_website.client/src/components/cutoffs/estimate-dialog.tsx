import { FC, ReactElement, useId, useState } from "react";
import { Dialog } from "@radix-ui/themes";
import { Cross2Icon } from "@radix-ui/react-icons";
import { useNavigate } from "react-router";
import { Area, AreaChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { Dragonblight } from "../../clients/Dragonblight";
import { ClassColor } from "../../helpers/classColorHelper";
import { TitleColors } from "../../helpers/ratingTierHelper";
import { realmDisplayName } from "../../helpers/realmNameHelper";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { isBlitzBracket, isShuffleBracket } from "../../helpers/solo-bracket-specs";
import { LadderPagination, MobileDetailRow, MobileDetailsDialog } from "../ladder-controls/ladder-controls";
import { getFlavor } from "../../helpers/game-flavor";
import "./estimate-dialog.css";

//a character needs this many wins in the season to be able to earn the title
function requiredWins(bracket: string): number {
  if (getFlavor() === "classic" || bracket == "rbg" || isShuffleBracket(bracket) || isBlitzBracket(bracket)) {
    return 50;
  }
  return 150;
}

const playersPerPage = 25;

interface EstimateDialogProps {
  region: string;
  title: string;
  icon?: string; // the title's icon
  subtitle?: string; // the spec or bracket it is earned in
  estimate: Dragonblight.EstimatedCutoff;
  //what opens the popup, when it shouldn't be the graph button
  trigger?: ReactElement;
}

//one point on the graph, flattened from a history point
interface ChartPoint {
  time: number;
  estimated: number;
  cutoff: number;
  rank: number;
  spots: number;
  alts: number;
}

function syncLabel(time: number): string {
  return new Date(time).toLocaleString(undefined, { month: "short", day: "numeric", hour: "numeric" });
}

function dayLabel(time: number): string {
  return new Date(time).toLocaleDateString(undefined, { month: "short", day: "numeric" });
}

//Every sync is saved, but the rating only moves on some of them. The graph keeps the syncs that moved it, plus the
//first and the newest, and curves through them instead of stepping from one to the next. Moves right after each other
//would put a kink in the curve, so only the last of those is kept.
function graphPoints(points: ChartPoint[], rating: "cutoff" | "estimated"): ChartPoint[] {
  const moved = points.filter((p, index) => index == 0 || p[rating] != points[index - 1][rating]);
  const newest = points[points.length - 1];
  if (newest != undefined && moved[moved.length - 1] != newest) {
    moved.push(newest);
  }
  if (moved.length < 3) {
    return moved;
  }
  const closest = (newest.time - moved[0].time) / 24;
  const kept = [newest];
  for (const point of moved.slice(1, -1).reverse()) {
    if (kept[0].time - point.time >= closest && point.time - moved[0].time >= closest) {
      kept.unshift(point);
    }
  }
  return [moved[0], ...kept];
}

//round numbers for the rating axis, with a little room above and below the line
function ratingTicks(ratings: number[]): number[] {
  const lowest = Math.min(...ratings);
  const highest = Math.max(...ratings);
  const step = [5, 10, 20, 25, 50, 100].find((size) => (highest - lowest) / size <= 4) ?? 200;
  const ticks = [];
  for (let tick = Math.floor((lowest - 3) / step) * step; tick < highest + 3 + step; tick += step) {
    ticks.push(tick);
  }
  return ticks;
}

//evenly spaced dates from the first point to the newest
function timeTicks(points: ChartPoint[]): number[] {
  if (points.length < 2) {
    return points.map((p) => p.time);
  }
  const first = points[0].time;
  const span = points[points.length - 1].time - first;
  return [0, 1, 2, 3, 4, 5, 6].map((tick) => first + (span * tick) / 6);
}

function roleText(entry: Dragonblight.EstimateInsideEntry): string {
  if (entry.isAlt) {
    return `Alt of ${entry.mainName}`;
  }
  return "Main";
}

//alts don't take a spot, so they read quieter than the mains
function rowClass(entry: Dragonblight.EstimateInsideEntry): string {
  if (entry.isAlt) {
    return "estimate-alt";
  }
  return "";
}

//the same icons as the rankings table, and a character without a synced profile shows the unknown one
function raceIcon(entry: Dragonblight.EstimateInsideEntry): string {
  if (!entry.raceName) {
    return "/unknown.png";
  }
  let genderSuffix = "-m";
  if (entry.gender == "Female") {
    genderSuffix = "-f";
  }
  return `/RaceIcons/${entry.raceName.toLowerCase().replace(" ", "")}${genderSuffix}.png`;
}

//ratings at or above the cutoff being looked at get the title's color
function PlayerRow({ entry, title, ratingCutoff, region, bracket }: { entry: Dragonblight.EstimateInsideEntry; title: string; ratingCutoff: number; region: string; bracket: string }) {
  const navigate = useNavigate();
  const winsNeeded = requiredWins(bracket) - entry.won;
  let ratingClass = "";
  if (entry.rating >= ratingCutoff && !entry.isAlt) {
    ratingClass = TitleColors(title);
  }
  return (
    <tr className={rowClass(entry)} onClick={() => navigate(`/profile/${region}/${entry.realm}/${entry.name}`)}>
      <td>{entry.rank}</td>
      <td>
        <div className="estimate-player">
          <img src={raceIcon(entry)} alt="" />
          <img src={classIcon(entry.className)} alt="" className="max-[640px]:hidden" />
          <img src={specIcon(entry.className, entry.specName)} alt="" className="max-[640px]:hidden" />
          <span style={{ color: ClassColor.get(entry.className) }}>{entry.name}</span>
        </div>
      </td>
      <td className="desktopOnly">{realmDisplayName(entry.realm)}</td>
      <td className={"estimate-rating " + ratingClass}>{entry.rating}</td>
      <td className="desktopOnly text-green-300">{entry.won}</td>
      <td className="desktopOnly text-red-300">{entry.lost}</td>
      <td className="desktopOnly">{roleText(entry)}</td>
      <td className="desktopOnly">
        {winsNeeded > 0 && <span className="cutoff-player-flag">Needs {winsNeeded} wins</span>}
      </td>
      {/* the popup's clicks still reach this row through React, and the row opens the profile */}
      <td className="mobileOnly" onClick={(event) => event.stopPropagation()}>
        <MobileDetailsDialog characterName={entry.name} className={entry.className} specName={entry.specName}>
          <MobileDetailRow label="Rank">{entry.rank}</MobileDetailRow>
          <MobileDetailRow label="Rating" valueClassName={ratingClass}>{entry.rating}</MobileDetailRow>
          <MobileDetailRow label="Server">{realmDisplayName(entry.realm)}</MobileDetailRow>
          <MobileDetailRow label="Wins" valueClassName="text-green-300">{entry.won}</MobileDetailRow>
          <MobileDetailRow label="Losses" valueClassName="text-red-300">{entry.lost}</MobileDetailRow>
          <MobileDetailRow label="Spot">{roleText(entry)}</MobileDetailRow>
          {winsNeeded > 0 && (
            <MobileDetailRow label="Title" valueClassName="cutoff-player-flag">Needs {winsNeeded} wins</MobileDetailRow>
          )}
        </MobileDetailsDialog>
      </td>
    </tr>
  );
}

const EstimateDialog: FC<EstimateDialogProps> = (props) => {
  const [detail, setDetail] = useState<Dragonblight.EstimateDetail>();
  const [hoveredIndex, setHoveredIndex] = useState<number>();
  const [view, setView] = useState<string>("original");
  const [page, setPage] = useState<number>(0);
  const fillId = useId();

  //only fetched when the popup opens, so the cards stay one request
  async function onOpenChange(open: boolean) {
    if (!open) {
      return;
    }
    setView("original");
    setPage(0);
    const client = new Dragonblight.PvpLeaderboardClient();
    setDetail(await client.getEstimateDetail(props.region, props.estimate.bracket, props.estimate.achievementId));
  }

  const points: ChartPoint[] = (detail?.history ?? []).map((p) => ({
    time: new Date(p.time).getTime(),
    estimated: p.estimatedRating,
    cutoff: p.ratingCutoff,
    rank: p.estimatedRank,
    spots: p.spots,
    alts: p.altsInside,
  }));

  const showEstimate = view === "estimated";

  //each view has its own line and color, and lists the characters inside its own cutoff
  let rating: "cutoff" | "estimated" = "cutoff";
  let colorClass = TitleColors(props.title);
  let players = detail?.qualifiedAtCutoff ?? [];
  let ratingCutoff = props.estimate.ratingCutoff;
  if (showEstimate) {
    rating = "estimated";
    colorClass = "estimate-guess";
    players = detail?.estimate?.inside ?? [];
    ratingCutoff = detail?.estimate?.estimatedRating ?? props.estimate.estimatedRating;
  }
  const chartPoints = graphPoints(points, rating);
  const yTicks = ratingTicks(chartPoints.map((p) => p[rating]));

  //the row above the graph shows the newest point until one is hovered
  const shownPoint = chartPoints[hoveredIndex ?? chartPoints.length - 1] ?? chartPoints[chartPoints.length - 1];

  //points only show on hover, but a line needs two points to draw, so a lone point would otherwise be invisible
  let lonePointDot: false | { r: number } = false;
  if (chartPoints.length == 1) {
    lonePointDot = { r: 4 };
  }

  //MoP's titles already name their bracket: "Grievous Gladiator (2v2)"
  let subtitle = props.subtitle ?? "";
  if (props.title.includes(`(${subtitle})`)) {
    subtitle = "";
  }

  function pickView(next: string) {
    setView(next);
    setPage(0);
    setHoveredIndex(undefined);
  }

  return (
    <Dialog.Root onOpenChange={onOpenChange}>
      <Dialog.Trigger>
        {props.trigger ?? (
          <button type="button" className="cutoff-estimate-button cutoff-estimate-open" aria-label="Cutoff graph" title="Cutoff graph">
            <svg width="20" height="20" viewBox="0 0 25 25" fill="none" aria-hidden>
              <path d="M5.5 5V19.5H20M7.5 16L11.5 11.5L15.5 14L19.5 8.5" stroke="currentColor" strokeWidth="1.8" />
            </svg>
          </button>
        )}
      </Dialog.Trigger>
      <Dialog.Content className="estimate-dialog" maxWidth="min(95vw, 1100px)">
        <section className="estimate-card estimate-graph">
          <header className="estimate-head">
            {/* a season whose icon hasn't been added yet goes without */}
            {props.icon && <img src={props.icon} alt="" className="estimate-head-icon" onError={(e) => { e.currentTarget.hidden = true; }} />}
            <div className="estimate-heading">
              <Dialog.Title className={"estimate-title " + TitleColors(props.title)}>{props.title}</Dialog.Title>
              <Dialog.Description className="estimate-subtitle">{subtitle}</Dialog.Description>
            </div>
            <div className="estimate-views">
              <button type="button" aria-pressed={!showEstimate} onClick={() => pickView("original")}>Original</button>
              <button type="button" aria-pressed={showEstimate} onClick={() => pickView("estimated")}>Estimated</button>
            </div>
            <Dialog.Close>
              <button type="button" className="estimate-close" aria-label="Close"><Cross2Icon width={18} height={18} /></button>
            </Dialog.Close>
          </header>

          <div className="estimate-readout">
            <strong className={colorClass}>{shownPoint?.[rating] ?? ratingCutoff}</strong>
            {shownPoint && !showEstimate && <span>Top {shownPoint.spots}</span>}
            {shownPoint && showEstimate && <span>Top {shownPoint.rank}</span>}
            {shownPoint && showEstimate && <span>{shownPoint.spots} spots + {shownPoint.alts} alts</span>}
            {shownPoint && <span>{syncLabel(shownPoint.time)}</span>}
          </div>

          <div className={"estimate-chart " + colorClass}>
            {chartPoints.length > 0 && (
              <ResponsiveContainer width="100%" height="100%">
                <AreaChart
                  data={chartPoints}
                  margin={{ top: 8, right: 22, bottom: 0, left: 0 }}
                  onMouseMove={(state) => setHoveredIndex(state.activeTooltipIndex)}
                  onMouseLeave={() => setHoveredIndex(undefined)}
                >
                  <defs>
                    <linearGradient id={fillId} x1="0" y1="0" x2="0" y2="1">
                      <stop offset="0%" stopColor="currentColor" stopOpacity={0.28} />
                      <stop offset="100%" stopColor="currentColor" stopOpacity={0} />
                    </linearGradient>
                  </defs>
                  <CartesianGrid stroke="#ffffff12" vertical={false} />
                  <XAxis
                    dataKey="time" type="number" domain={["dataMin", "dataMax"]} ticks={timeTicks(chartPoints)} tickFormatter={dayLabel}
                    interval="preserveStartEnd" minTickGap={24} fontSize={11} tickLine={false} axisLine={false} height={24}
                  />
                  <YAxis
                    domain={[yTicks[0], yTicks[yTicks.length - 1]]} ticks={yTicks} interval={0}
                    fontSize={11} tickLine={false} axisLine={false} width={44}
                  />
                  {/* draws only its line, and Recharts needs it to show the hovered point */}
                  <Tooltip content={() => null} cursor={{ stroke: "#ffffff40" }} />
                  <Area
                    type="monotone" dataKey={rating} stroke="currentColor" strokeWidth={2} fill={`url(#${fillId})`}
                    dot={lonePointDot} activeDot={{ r: 4.5, fill: "currentColor", stroke: "#14161b", strokeWidth: 2 }} isAnimationActive={false}
                  />
                </AreaChart>
              </ResponsiveContainer>
            )}
          </div>
        </section>

        <section className="estimate-card estimate-players">
          <div className="estimate-players-head">
            <h3>Players in range {detail && <span>{players.length}</span>}</h3>
            {players.length > playersPerPage && (
              <LadderPagination
                page={page}
                onPageChange={setPage}
                size="compact"
                className=""
                navClassName=""
                totalPages={Math.ceil(players.length / playersPerPage)}
              />
            )}
          </div>
          <table className="estimate-table">
            <thead>
              <tr>
                <th>Rank</th>
                <th>Character</th>
                <th className="desktopOnly">Realm</th>
                <th>Rating</th>
                <th className="desktopOnly">Wins</th>
                <th className="desktopOnly">Losses</th>
                <th className="desktopOnly">Spot</th>
                <th className="desktopOnly"></th>
                <th className="mobileOnly">Details</th>
              </tr>
            </thead>
            <tbody>
              {players.slice(page * playersPerPage, (page + 1) * playersPerPage).map((entry) => (
                <PlayerRow key={entry.characterId} entry={entry} title={props.title} ratingCutoff={ratingCutoff} region={props.region} bracket={props.estimate.bracket} />
              ))}
            </tbody>
          </table>
          {players.length > playersPerPage && (
            <LadderPagination
              page={page}
              onPageChange={setPage}
              size="compact"
              className="estimate-pages"
              navClassName="flex justify-end"
              totalPages={Math.ceil(players.length / playersPerPage)}
              totalItems={players.length}
              perPage={playersPerPage}
              itemLabel="Players"
              showCount
            />
          )}
        </section>
      </Dialog.Content>
    </Dialog.Root>
  );
};

export default EstimateDialog;
