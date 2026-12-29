import { FC, ReactElement, ReactNode, useEffect, useId, useState } from "react";
import { Dialog } from "@radix-ui/themes";
import { Cross2Icon } from "@radix-ui/react-icons";
import { Area, AreaChart, CartesianGrid, ReferenceDot, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { useParams } from "react-router";
import { Dragonblight } from "../../../clients/Dragonblight";
import { getFlavor } from "../../../helpers/game-flavor";
import { dayLabel, ratingTicks, timeTicks } from "../../../helpers/rating-graph";
import { RankOneColor, retailTier, TitleColors } from "../../../helpers/ratingTierHelper";
//the same card, readout and graph as the cutoff popup
import "../../cutoffs/estimate-dialog.css";
import "./rating-history.css";


interface RatingHistoryDialogProps {
    title: string;
    bracketType: string;
    specId?: number;
    currentRating?: number; // what the rating card shows, and the title it earns
    currentTitle?: string;
}

//one point on the graph; time is a number so the gaps between points match the real time between them
interface ChartPoint {
    time: number;
    rating: number;
    change: number;
    rank: number;
    sessionWon: number;
    sessionLost: number;
    title: string; // the title held at the time, or ""
    colorClass: string;
    cutoff?: number;
}

const hour = 60 * 60 * 1000;
const day = 24 * hour;

function hourLabel(time: number): string {
    return new Date(time).toLocaleTimeString(undefined, { hour: "numeric", minute: "2-digit" });
}

function fullTimeLabel(time: number): string {
    return new Date(time).toLocaleString(undefined, { month: "short", day: "numeric", hour: "numeric", minute: "2-digit" });
}

//"Hero of the Horde: Venomous" and "Gladiator (3v3)" without the season and the bracket
function shortTitle(title: string): string {
    return title.split(":")[0].replace(/\s*\([^)]*\)$/, "").trim();
}

//The title a point held and its color, the same as the rating cards: a title from the ladder, else the one retail
//gives for the rating alone. MoP's lower titles have cutoffs that move and no history, so there they are unknown.
function heldTitle(point: Dragonblight.RatingHistoryPoint): { title: string; colorClass: string } {
    const isRetail = getFlavor() === "retail";
    if (point.title) {
        let colorClass = TitleColors(point.title);
        //Legend and Hero share Elite's purple, so retail's ladder titles all take the cards' orange
        if (isRetail) {
            colorClass = RankOneColor;
        }
        return { title: shortTitle(point.title), colorClass: colorClass };
    }
    if (isRetail) {
        const tier = retailTier(point.rating)?.title;
        return { title: tier ?? "", colorClass: TitleColors(tier) };
    }
    return { title: "", colorClass: TitleColors(undefined) };
}

//what the session did to the rating; the first point has nothing to compare with
function ChangeFact({ change }: { change: number }) {
    if (change > 0) {
        return <span className="text-green-300">+{change}</span>;
    }
    if (change < 0) {
        return <span className="text-red-300">−{-change}</span>;
    }
    return null;
}

//days along the bottom, or times when it all happened in a day, few enough that none repeats
function dateAxis(points: ChartPoint[]): { ticks: number[]; label: (time: number) => string } {
    const span = points[points.length - 1].time - points[0].time;
    if (points.length > 1 && span < day) {
        let count = 4;
        if (span < 2 * hour) {
            count = 2;
        }
        return { ticks: timeTicks(points, count), label: hourLabel };
    }
    return { ticks: timeTicks(points, Math.min(7, Math.max(2, Math.floor(span / day) + 1))), label: dayLabel };
}

//Colors the line along its length by the title held at each point. It changes where the rating
//crosses the cutoff, or halfway between the two points when that isn't known.
function lineStops(points: ChartPoint[]): ReactElement[] {
    const first = points[0].time;
    const span = points[points.length - 1].time - first;
    const stops = [<stop key="first" offset={0} className={points[0].colorClass} stopColor="currentColor" />];
    for (let i = 1; i < points.length; i++) {
        const before = points[i - 1];
        const after = points[i];
        if (before.colorClass === after.colorClass) {
            continue;
        }
        let share = 0.5;
        const higher = [before, after].sort((a, b) => b.rating - a.rating)[0];
        const crossing = ((higher.cutoff ?? 0) - before.rating) / (after.rating - before.rating);
        if (higher.cutoff && crossing >= 0 && crossing <= 1) {
            share = crossing;
        }
        const offset = (before.time + (after.time - before.time) * share - first) / span;
        stops.push(<stop key={`${i}-before`} offset={offset - 0.008} className={before.colorClass} stopColor="currentColor" />);
        stops.push(<stop key={`${i}-after`} offset={offset + 0.008} className={after.colorClass} stopColor="currentColor" />);
    }
    return stops;
}

//The cutoff gets a line only when it fits the axis the ratings already use, and breaks where it isn't known. MoP's points can each be
//measured against another title, and those cutoffs don't make one line.
function showsCutoffLine(points: ChartPoint[], yTicks: number[], titles: Set<string | undefined>): boolean {
    const cutoffs = points.map((p) => p.cutoff).filter((cutoff) => cutoff !== undefined);
    return titles.size <= 1 && cutoffs.length > 1
        && Math.min(...cutoffs) >= yTicks[0] && Math.max(...cutoffs) <= yTicks[yTicks.length - 1];
}

interface RatingHistoryChartProps {
    region: string | undefined;
    server: string | undefined;
    characterName: string | undefined;
    bracketType: string;
    specId?: number;
    currentRating?: number; // what the rating card shows, and the title it earns
    currentTitle?: string;
}

//the rating history graph for one character and bracket, read when it's first shown
export const RatingHistoryChart: FC<RatingHistoryChartProps> = (props) => {
    const [history, setHistory] = useState<Dragonblight.RatingHistoryPoint[]>();
    const [failed, setFailed] = useState<boolean>(false);
    const { region, server, characterName, bracketType, specId } = props;

    const [hoveredIndex, setHoveredIndex] = useState<number>();
    const graphId = useId();

    useEffect(() => {
        let live = true;
        const client = new Dragonblight.PvpStatClient();
        const slug = server?.replace(" ", "-");
        client.getRatingHistory(slug, characterName, region, bracketType, specId)
            .then((h) => {
                if (live) {
                    setHistory(h);
                }
            })
            .catch(() => {
                if (live) {
                    setFailed(true);
                }
            });
        return () => {
            live = false;
        };
    }, [region, server, characterName, bracketType, specId]);

    const points: ChartPoint[] = (history ?? []).map((p, index, all) => {
        //the first point has nothing before it, so it stays at 0 - 0
        let sessionWon = 0;
        let sessionLost = 0;
        if (index > 0) {
            sessionWon = p.won - all[index - 1].won;
            sessionLost = p.lost - all[index - 1].lost;
        }
        return {
            time: new Date(p.recordedAt).getTime(),
            rating: p.rating,
            change: p.change,
            rank: p.rank,
            sessionWon: sessionWon,
            sessionLost: sessionLost,
            ...heldTitle(p),
            cutoff: p.cutoff ?? undefined,
        };
    });

    let message: ReactNode;
    if (failed) {
        message = "Could not load";
    }
    else if (!history) {
        message = "Loading...";
    }
    else if (points.length == 0) {
        message = "No history yet";
    }
    if (message) {
        return <p className="rating-history-message">{message}</p>;
    }

    //the row above the graph shows the newest point until one is hovered
    const shown = points[hoveredIndex ?? points.length - 1] ?? points[points.length - 1];
    //the card knows today's cutoffs, so the newest point can still name a title its history doesn't have
    let shownTitle = shown.title;
    let shownColor = shown.colorClass;
    if (!shownTitle && props.currentTitle && shown === points[points.length - 1] && shown.rating === props.currentRating) {
        shownTitle = shortTitle(props.currentTitle);
        shownColor = TitleColors(props.currentTitle);
    }
    const ratings = points.map((p) => p.rating);
    const yTicks = ratingTicks(ratings, 500);
    const dates = dateAxis(points);
    const ladderTitles = new Set((history ?? []).map((p) => p.title).filter((title) => title));

    //a flat line has no height for a gradient to work with, so it takes the shown point's color
    let lineColor = `url(#${graphId}-line)`;
    if (Math.min(...ratings) == Math.max(...ratings)) {
        lineColor = "currentColor";
    }

    return (
        <div>
            <div className="estimate-readout rating-history-readout">
                <strong className={shownColor}>{shown.rating}</strong>
                {shownTitle && <span className={shownColor}>{shownTitle}</span>}
                {shown.rank > 0 && <span>Rank {shown.rank.toLocaleString("en-US")}</span>}
                <ChangeFact change={shown.change} />
                {/* a new season starts the counts over, which would read as less than none */}
                {shown.sessionWon >= 0 && shown.sessionLost >= 0 && shown.sessionWon + shown.sessionLost > 0 && (
                    <span>
                        <span className="text-green-300">{shown.sessionWon}</span> - <span className="text-red-300">{shown.sessionLost}</span>
                    </span>
                )}
                {shown.cutoff && <span>Cutoff {shown.cutoff.toLocaleString("en-US")}</span>}
                <span>{fullTimeLabel(shown.time)}</span>
            </div>
            <div className={"estimate-chart " + shownColor}>
                <ResponsiveContainer width="100%" height="100%">
                    <AreaChart
                        data={points}
                        margin={{ top: 8, right: 28, bottom: 0, left: 0 }}
                        onMouseMove={(state) => setHoveredIndex(state.activeTooltipIndex)}
                        onMouseLeave={() => setHoveredIndex(undefined)}
                    >
                        <defs>
                            <linearGradient id={`${graphId}-line`}>{lineStops(points)}</linearGradient>
                            <linearGradient id={`${graphId}-fade`} x1="0" y1="0" x2="0" y2="1">
                                <stop offset="0%" stopColor="#ffffff" stopOpacity={0.28} />
                                <stop offset="100%" stopColor="#ffffff" stopOpacity={0} />
                            </linearGradient>
                            <mask id={`${graphId}-mask`} maskContentUnits="objectBoundingBox">
                                <rect width="1" height="1" fill={`url(#${graphId}-fade)`} />
                            </mask>
                        </defs>
                        <CartesianGrid stroke="#ffffff12" vertical={false} />
                        <XAxis
                            dataKey="time" type="number" domain={["dataMin", "dataMax"]} ticks={dates.ticks} tickFormatter={dates.label}
                            interval="preserveStartEnd" minTickGap={24} fontSize={11} tickLine={false} axisLine={false} height={24}
                        />
                        <YAxis
                            domain={[yTicks[0], yTicks[yTicks.length - 1]]} ticks={yTicks} interval={0}
                            fontSize={11} tickLine={false} axisLine={false} width={44}
                        />
                        {/* draws nothing, but Recharts needs it to find the hovered point */}
                        <Tooltip content={() => null} cursor={false} />
                        {/* placed on the shown point, as Recharts' own line is off while the popup is still opening */}
                        {hoveredIndex !== undefined && <ReferenceLine x={shown.time} stroke="#ffffff40" />}
                        <Area
                            type="monotone" dataKey="rating" stroke="none" fill={lineColor} fillOpacity={1} mask={`url(#${graphId}-mask)`}
                            activeDot={false} isAnimationActive={false}
                        />
                        {showsCutoffLine(points, yTicks, ladderTitles) && (
                            <Area
                                type="linear" dataKey="cutoff" stroke="#ffffff59" strokeWidth={1} strokeDasharray="3 4" fill="none"
                                activeDot={false} isAnimationActive={false}
                            />
                        )}
                        <Area
                            type="monotone" dataKey="rating" stroke={lineColor} strokeWidth={2} fill="none" dot={false}
                            activeDot={false} isAnimationActive={false}
                        />
                        {/* a line needs two points to draw, so a lone one always shows its dot */}
                        {(hoveredIndex !== undefined || points.length == 1) && (
                            <ReferenceDot x={shown.time} y={shown.rating} r={4.5} fill="currentColor" stroke="#14161b" strokeWidth={2} />
                        )}
                    </AreaChart>
                </ResponsiveContainer>
            </div>
        </div>
    );
};

//the profile page's history button: the graph opens in a popup, only fetched when it opens
const RatingHistoryDialog: FC<RatingHistoryDialogProps> = (props) => {
    const { region, server, characterName } = useParams();
    return (
        <Dialog.Root>
            <Dialog.Trigger>
                <button type="button" className="rating-history-trigger" aria-label={`${props.title} rating history`} title="Rating history">
                    <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                        <path d="M4 4v16h16" />
                        <path d="m8 15 3.5-4 3 2.5L20 7" />
                    </svg>
                </button>
            </Dialog.Trigger>
            <Dialog.Content className="estimate-dialog rating-history-dialog" maxWidth="min(95vw, 900px)">
                <section className="estimate-card estimate-graph">
                    <header className="estimate-head">
                        <div className="estimate-heading">
                            <Dialog.Title className="estimate-title">{props.title}</Dialog.Title>
                            <Dialog.Description className="estimate-subtitle">Rating history</Dialog.Description>
                        </div>
                        <Dialog.Close>
                            <button type="button" className="estimate-close" aria-label="Close"><Cross2Icon width={18} height={18} /></button>
                        </Dialog.Close>
                    </header>
                    <RatingHistoryChart region={region} server={server} characterName={characterName} bracketType={props.bracketType} specId={props.specId}
                        currentRating={props.currentRating} currentTitle={props.currentTitle} />
                </section>
            </Dialog.Content>
        </Dialog.Root>
    );
};

export default RatingHistoryDialog;
