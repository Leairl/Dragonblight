import { CSSProperties, FC, ReactNode, useCallback, useEffect, useMemo, useState } from "react";
import { Heading } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import { ClassColor } from "../../helpers/classColorHelper";
import { itemTooltipParams, QualityColor, slotName } from "../../helpers/equipmentHelper";
import { wowheadUrl } from "../../helpers/game-flavor";
import { getPvpGearGain } from "../../helpers/pvpStats";
import { secondaryStatsAttr } from "../../helpers/wowhead-item-stats";
import ItemLevelToggle from "../item-level-toggle/item-level-toggle";
import { EquipmentDiff, SideDiff, SlotDiff } from "./equipment-diff";
import "./compare-damage.css";
import { refreshWowheadLinks } from "../../helpers/wowhead-links";

//How much more or less damage the left character, the one being looked at, does than the right one, simulated by
//the server once it is asked to, and what each piece of gear adds to it. Percents are of the right character's
//damage; positive means the left character does more.

type Item = Dragonblight.EquippedItem;
type Answer = Dragonblight.SimulationAnswer;
type Step = Dragonblight.SimulationStep;

export interface DamageSide {
  region: string;
  server: string;
  name: string;
  displayName: string;
  specId?: number;
  equipment?: Dragonblight.CharacterEquipmentSummary;
}

interface CompareDamageProps {
  left: DamageSide;
  right: DamageSide;
  className?: string;
  pvp: boolean;
  //the page's equipment diff, which pairs up rings and trinkets the way the server does
  diff: EquipmentDiff;
}

const POLL_MS = 2000;
//answers that never came, in a row, before giving up
const MAX_MISSES = 3;
//finished simulations, for the visit
const finished = new Map<string, Answer>();

//An answer that asking again right away would not change, as a status of its own
function refusedStatus(error: unknown): string | undefined {
  if (!Dragonblight.ApiException.isApiException(error)) {
    return undefined;
  }
  if (error.status == 429) {
    return "busy";
  }
  if (error.status == 404) {
    return "notFound";
  }
  if (error.status == 400) {
    return "unavailable";
  }
  return undefined;
}

//comparisons that were asked for and have not ended yet, with what was last heard of them, so that one goes on after a
//look at another tab
const started = new Map<string, Answer>();
//The server repeats a failure for 10 seconds, so that everyone waiting for it hears of it. A new try outlasts that.
const FAILURE_MS = 12000;
//how long the full bar is seen before the answer takes its place
const FULL_MS = 600;

type Simulation = { answer?: Answer; asked: boolean; start: () => void };

//Looks whether the two can be compared, then waits for start. From there it asks the server until the comparison is
//finished, and stops when the tab is left.
function useSimulation(left: DamageSide, right: DamageSide, pvp: boolean): Simulation {
  const { region: lr, server: ls, name: ln } = left;
  const { region: rr, server: rs, name: rn } = right;
  const key = [lr, ls, ln, rr, rs, rn, pvp].join("/");
  const [state, setState] = useState<{ key: string; answer?: Answer }>({ key: "" });
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    if (finished.has(key)) {
      return;
    }
    let cancelled = false;
    let timer: number | undefined;
    let misses = 0;
    const asked = started.has(key);
    //when to believe a failure that comes before any other answer
    let believeFrom = 0;
    if (attempt > 0) {
      believeFrom = Date.now() + FAILURE_MS;
    }
    const client = new Dragonblight.SimulationClient();
    const end = (answer: Answer) => {
      started.delete(key);
      setState({ key, answer });
    };
    const ask = () => {
      client
        .compare(lr, ls.replace(" ", "-"), ln, rr, rs.replace(" ", "-"), rn, pvp, asked)
        .then((answer) => {
          if (cancelled) {
            return;
          }
          misses = 0;
          if (!asked) {
            //whatever it is up to, it is shown once it is asked for
            if (answer.status != "unsupported" && answer.status != "unavailable") {
              answer = { status: "ready", position: 0 };
            }
            setState({ key, answer });
          } else if (answer.status == "done" && answer.result != undefined) {
            setState({ key, answer: { status: "running", position: 0, progress: 100 } });
            timer = window.setTimeout(() => {
              finished.set(key, answer);
              end(answer);
            }, FULL_MS);
          } else if (answer.status == "queued" || answer.status == "running") {
            believeFrom = 0;
            started.set(key, answer);
            setState({ key, answer });
            timer = window.setTimeout(ask, POLL_MS);
          } else if (answer.status == "failed" && Date.now() < believeFrom) {
            timer = window.setTimeout(ask, POLL_MS);
          } else {
            end(answer);
          }
        })
        .catch((error: unknown) => {
          if (cancelled) {
            return;
          }
          const refused = refusedStatus(error);
          if (refused != undefined) {
            end({ status: refused, position: 0 });
            return;
          }
          if (!asked) {
            setState({ key, answer: { status: "ready", position: 0 } });
            return;
          }
          misses++;
          if (misses < MAX_MISSES) {
            timer = window.setTimeout(ask, POLL_MS);
          } else {
            end({ status: "failed", position: 0 });
          }
        });
    };
    ask();
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [key, lr, ls, ln, rr, rs, rn, pvp, attempt]);
  const start = useCallback(() => {
    const answer = { status: "queued", position: 0 };
    started.set(key, answer);
    setState({ key, answer });
    setAttempt((n) => n + 1);
  }, [key]);
  let answer = finished.get(key);
  if (answer == undefined && state.key == key) {
    answer = state.answer;
  }
  if (answer == undefined) {
    answer = started.get(key);
  }
  return { answer, asked: started.has(key), start };
}

type Comparison = { gear: number; overall: number; error: number; steps: Step[] };

//The server measures from the left character to the right one. This turns it round: everything becomes a share of the
//right character's damage, which keeps the steps adding up to the gear.
function fromLeft(result: Dragonblight.SimulationResult): Comparison {
  const turn = -result.leftDps / result.rightDps;
  return {
    gear: result.gearPercent * turn,
    overall: result.overallPercent * turn,
    error: Math.abs(result.errorPercent * turn),
    steps: (result.steps ?? []).map((step) => ({
      ...step,
      percent: step.percent * turn,
      parts: step.parts?.map((part) => ({ ...part, percent: part.percent * turn })),
    })),
  };
}

//Percents are shown in tenths. Each is rounded so that together they make exactly the total shown:
//all are rounded down, then the ones that lost the most get the missing tenths back.
function toTenths(percents: number[], total: number): number[] {
  const floors = percents.map((p) => Math.floor(p * 10));
  let missing = total - floors.reduce((sum, n) => sum + n, 0);
  const byLoss = percents.map((p, i) => ({ i, loss: p * 10 - floors[i] })).sort((a, b) => b.loss - a.loss);
  for (const { i } of byLoss) {
    if (missing > 0) {
      floors[i]++;
      missing--;
    }
  }
  return floors;
}

function signed(value: number, text: string): string {
  if (value > 0) {
    return `+${text}`;
  }
  if (value < 0) {
    return `−${text}`;
  }
  return text;
}

const percentText = (tenths: number) => signed(tenths, `${(Math.abs(tenths) / 10).toFixed(1)}%`);
const amount = (value: number) => signed(value, Math.abs(value).toLocaleString("en-US"));
const whole = (value: number) => Math.round(value).toLocaleString("en-US");

function toneOf(value: number): string {
  if (value > 0) {
    return "damage-better";
  }
  if (value < 0) {
    return "damage-worse";
  }
  return "";
}

const statTypes: [type: string, label: string, gain: "primary" | "crit" | "haste" | "mastery" | "versatility"][] = [
  ["STRENGTH", "Strength", "primary"],
  ["AGILITY", "Agility", "primary"],
  ["INTELLECT", "Intellect", "primary"],
  ["CRIT_RATING", "Crit", "crit"],
  ["HASTE_RATING", "Haste", "haste"],
  ["MASTERY_RATING", "Mastery", "mastery"],
  ["VERSATILITY", "Versatility", "versatility"],
];

//An item's damage stats at the item level shown, by label. Undefined when the stats at a raised item
//level could not be read.
async function itemStats(item: Item, ilvl: number): Promise<Map<string, number> | undefined> {
  const gain = await getPvpGearGain({ equipped_items: [item] } as Dragonblight.CharacterEquipmentSummary, new Map([[item, ilvl]]));
  if (ilvl > (item.level?.value ?? 0) && Object.values(gain).every((v) => v == 0)) {
    return undefined;
  }
  const stats = new Map<string, number>();
  for (const [type, label, key] of statTypes) {
    const own = item.stats?.find((s) => s.type?.type == type && !s.is_negated);
    if (own != undefined) {
      stats.set(label, own.value + gain[key]);
    }
  }
  return stats;
}

type StatChange = [label: string, change: number];

//what a step's items change in stats, biggest first
async function statChanges(slots: SlotDiff[]): Promise<StatChange[]> {
  const total = new Map<string, number>();
  for (const slot of slots) {
    for (const [side, sign] of [[slot.left, 1], [slot.right, -1]] as [SideDiff, number][]) {
      if (side.item == undefined) {
        continue;
      }
      const stats = await itemStats(side.item, side.ilvl);
      if (stats == undefined) {
        return [];
      }
      stats.forEach((value, label) => total.set(label, (total.get(label) ?? 0) + sign * value));
    }
  }
  return [...total].filter(([, change]) => change != 0).sort((a, b) => Math.abs(b[1]) - Math.abs(a[1]));
}

const slotsKey = (slots: string[] | undefined) => (slots ?? []).join("+");

//every step's stat changes, by the slots it covers
function useStatChanges(steps: Step[], diff: EquipmentDiff): Map<string, StatChange[]> {
  const [state, setState] = useState<{ diff?: EquipmentDiff; changes: Map<string, StatChange[]> }>({ changes: new Map() });
  useEffect(() => {
    let cancelled = false;
    Promise.all(
      steps.map(async (step): Promise<[string, StatChange[]]> => [slotsKey(step.slots), await statChanges(slotsOf(step, diff))])
    ).then((entries) => {
      if (!cancelled) {
        setState({ diff, changes: new Map(entries) });
      }
    });
    return () => {
      cancelled = true;
    };
  }, [steps, diff]);
  if (state.diff != diff) {
    return new Map();
  }
  return state.changes;
}

function slotsOf(step: Step, diff: EquipmentDiff): SlotDiff[] {
  if (step.kind == "set") {
    return [];
  }
  const numbers = (step.slots ?? []).map((type) => slotName.indexOf(type.toLowerCase()));
  return diff.slots.filter((s) => numbers.includes(s.slot));
}

//The class set's bonus a character has: 4, 2 or 0 pieces. The PvP trinkets' set has no 4-piece bonus.
//Sets come without an id or name, so a set is told apart by the pieces it lists.
function setBonus(equipment: Dragonblight.CharacterEquipmentSummary | undefined): number {
  const worn = new Map<string, number>();
  for (const item of equipment?.equipped_items ?? []) {
    if (item.set?.effects?.some((e) => e.required_count == 4)) {
      const key = (item.set.items ?? []).map((i) => i.item?.id).join(",");
      worn.set(key, (worn.get(key) ?? 0) + 1);
    }
  }
  const most = Math.max(0, ...worn.values());
  if (most >= 4) {
    return 4;
  }
  if (most >= 2) {
    return 2;
  }
  return 0;
}

const averageLevel = (sides: SideDiff[]) => Math.round(sides.reduce((sum, s) => sum + s.ilvl, 0) / sides.length);

const unsupportedText: Record<string, string> = {
  class: "Different classes",
  spec: "Different specializations",
  healer: "Not available for healers",
  talents: "Talents not readable",
};
const partLabels: Record<string, string> = { item: "Item", enchant: "Enchant", gems: "Gems" };
const noSteps: Step[] = [];

const CompareDamage: FC<CompareDamageProps> = ({ left, right, className, pvp, diff }) => {
  const { answer, asked, start } = useSimulation(left, right, pvp);
  const status = answer?.status;
  let result: Dragonblight.SimulationResult | undefined;
  if (status == "done") {
    result = answer?.result;
  }
  const comparison = useMemo(() => {
    if (result != undefined) {
      return fromLeft(result);
    }
  }, [result]);
  const steps = comparison?.steps ?? noSteps;
  const changes = useStatChanges(steps, diff);

  useEffect(() => {
    refreshWowheadLinks();
  });

  const gear = Math.round((comparison?.gear ?? 0) * 10);
  const overall = Math.round((comparison?.overall ?? 0) * 10);
  const error = comparison?.error ?? 0;
  const tenths = toTenths(steps.map((s) => s.percent), gear);
  const rows = steps.map((step, i) => ({ step, tenths: tenths[i] }));
  rows.sort((a, b) => Math.abs(b.step.percent) - Math.abs(a.step.percent));
  const largest = Math.max(...steps.map((s) => Math.abs(s.percent)), 0.1);
  const nameColor: CSSProperties = { color: ClassColor.get(className ?? "") };

  let verdict = "No difference";
  if (isClear(overall)) {
    verdict = `${left.displayName} does more damage`;
    if (overall < 0) {
      verdict = `${left.displayName} does less damage`;
    }
  }

  let waiting = "Simulating";
  if (status == "queued") {
    waiting = "Queued";
    if (answer!.position > 0) {
      waiting = `Queued, ${answer!.position} ahead`;
    }
  }

  let message: ReactNode;
  if (status == "unsupported") {
    message = unsupportedText[answer?.reason ?? ""] ?? "Not available";
  } else if (status == "unavailable") {
    message = "Not available";
  } else if (status == "notFound") {
    message = "Character not found";
  } else if (status == "busy") {
    message = (
      <>
        Too many simulations waiting
        <button type="button" className="damage-retry" onClick={start}>
          Try again
        </button>
      </>
    );
  } else if (status == "failed" || (status == "done" && result == undefined)) {
    message = (
      <>
        Simulation failed
        <button type="button" className="damage-retry" onClick={start}>
          Try again
        </button>
      </>
    );
  }

  return (
    <section className="damage-card" aria-labelledby="damage-title" aria-busy={asked}>
      <div className="damage-head">
        <Heading as="h2" id="damage-title">
          Damage Sim
        </Heading>
        <div className="sr-only" role="status">
          {asked && waiting}
          {comparison != undefined && `${verdict}, ${percentText(overall)}`}
        </div>
        <ItemLevelToggle />
      </div>
      {getBody()}
    </section>
  );

  //beyond what the simulation cannot tell from chance
  function isClear(value: number): boolean {
    return value != 0 && Math.abs(value) > error * 10;
  }

  function clearTone(value: number): string {
    if (isClear(value)) {
      return toneOf(value);
    }
    return "";
  }

  function getBody() {
    if (message != undefined) {
      return (
        <div className="damage-message" role="alert">
          {message}
        </div>
      );
    }
    if (comparison != undefined) {
      return (
        <>
          {getAnswer()}
          {getBreakdown()}
        </>
      );
    }
    if (answer == undefined && !asked) {
      return <div className="damage-message" />;
    }
    if (asked) {
      const progress = answer?.progress ?? 0;
      return (
        <div className="damage-message">
          <div className="damage-big">{progress}%</div>
          <div
            className="damage-progress"
            role="progressbar"
            aria-label="Simulation"
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={progress}
          >
            <i className={getFullClass(progress)} style={{ width: `${progress}%` }} />
          </div>
          {waiting}
        </div>
      );
    }
    return (
      <div className="damage-message">
        <div className="damage-question">
          Simulate <span style={nameColor}>{left.displayName}</span> against <span style={nameColor}>{right.displayName}</span>?
        </div>
        <button type="button" className="damage-retry damage-start" onClick={start}>
          Simulate
        </button>
      </div>
    );
  }

  function getFullClass(progress: number): string | undefined {
    if (progress == 100) {
      return "full";
    }
    return undefined;
  }

  function getAnswer() {
    return (
      <div className="damage-answer">
        <div className="damage-gear">
          <div className={`damage-big ${clearTone(overall)}`}>{percentText(overall)}</div>
          <div className="damage-who">{verdict}</div>
        </div>
        <div className="damage-figures">
          {getFigure("Gear", percentText(gear))}
          {getFigure("Talents and race", percentText(overall - gear))}
          {getFigure(`${left.displayName} DPS`, whole(result?.leftDps ?? 0))}
          {getFigure(`${right.displayName} DPS`, whole(result?.rightDps ?? 0))}
        </div>
      </div>
    );
  }

  function getFigure(label: string, value: string) {
    return (
      <div className="damage-figure">
        <b>{value}</b>
        <div className="damage-label">{label}</div>
      </div>
    );
  }

  function getBreakdown() {
    if (steps.length == 0) {
      return <div className="damage-message">Same gear</div>;
    }
    return (
      <>
        <div className="damage-row damage-names" style={nameColor}>
          <span className="damage-left">{left.displayName}</span>
          <span className="damage-right">{right.displayName}</span>
        </div>
        <ul>{rows.map((row) => getRow(row.step, row.tenths))}</ul>
        <div className="damage-row damage-total">
          <div className="damage-slot">Gear</div>
          <div className={`damage-percent ${clearTone(gear)}`}>{percentText(gear)}</div>
        </div>
        <div className="damage-source">
          SimulationCraft · ±{error.toFixed(1)}%
        </div>
      </>
    );
  }

  function getRow(step: Step, shown: number) {
    const slots = slotsOf(step, diff);
    let label = slots[0]?.label ?? "";
    if (step.kind == "weapons") {
      label = "Weapons";
    } else if (step.kind == "set") {
      label = "Set bonus";
    }
    let quiet = "";
    if (shown == 0 || Math.abs(step.percent) <= error) {
      quiet = "quiet";
    }
    return (
      <li key={`${step.kind}-${slotsKey(step.slots)}`} className={`damage-row ${quiet}`}>
        <div className="damage-slot">{label}</div>
        <div className="damage-left" data-spec-id={left.specId}>
          {getSide(step, slots.map((s) => s.left), left)}
        </div>
        <div className="damage-right" data-spec-id={right.specId}>
          {getSide(step, slots.map((s) => s.right), right)}
        </div>
        {getBar(label, step.percent, shown)}
        <div className={`damage-percent ${toneOf(shown)}`}>{percentText(shown)}</div>
        <ul className="damage-why">
          {step.kind == "set" && getSetFacts()}
          {step.kind != "set" && getFacts(step, slots)}
        </ul>
        {getParts(step, slots)}
      </li>
    );
  }

  function getBar(label: string, percent: number, shown: number) {
    let name = `${label}: no difference`;
    if (shown != 0) {
      name = `${label}: ${left.displayName} ${percentText(shown)}`;
    }
    return (
      <div className="damage-bar" role="img" aria-label={name}>
        {shown != 0 && (
          <i className={toneOf(shown)} style={{ "--fill": Math.min(1, Math.abs(percent) / largest) } as CSSProperties} />
        )}
      </div>
    );
  }

  function getSide(step: Step, sides: SideDiff[], owner: DamageSide): ReactNode {
    if (step.kind == "set") {
      const pieces = setBonus(owner.equipment);
      if (pieces == 0) {
        return <span className="damage-none">No set bonus</span>;
      }
      return <span className="damage-item-name">{pieces}-piece set</span>;
    }
    const worn = sides.filter((s) => s.item != undefined);
    if (worn.length == 0) {
      return <span className="damage-none">Empty</span>;
    }
    return worn.map((side) => getItem(side));
  }

  function getItem(side: SideDiff) {
    const item = side.item!;
    const href = wowheadUrl(`item=${item.item?.id}`);
    const tooltip = itemTooltipParams(item, side.ilvl);
    //a new element per item level, since Wowhead keeps the tooltip it first read off a link
    return (
      <div key={`${item.slot?.type}-${side.ilvl}`} className="damage-item">
        <a className="diff-icon" href={href} rel={tooltip} data-db-stats={secondaryStatsAttr(item)} aria-label={item.name}></a>
        <div className="damage-item-text">
          <a
            className="damage-item-name"
            style={{ color: QualityColor[item.quality?.type ?? ""] }}
            href={href}
            data-wowhead={tooltip}
            data-db-stats={secondaryStatsAttr(item)}
          >
            {item.name}
          </a>
          <small>{side.ilvl}</small>
        </div>
      </div>
    );
  }

  function getSetFacts() {
    const mine = setBonus(left.equipment);
    const theirs = setBonus(right.equipment);
    const facts: ReactNode[] = [];
    for (const pieces of [2, 4]) {
      if (mine >= pieces && theirs < pieces) {
        facts.push(<li key={pieces}>+ {pieces}-piece set</li>);
      } else if (theirs >= pieces && mine < pieces) {
        facts.push(<li key={pieces}>− {pieces}-piece set</li>);
      }
    }
    if (facts.length == 0) {
      facts.push(<li key="other">Different set</li>);
    }
    return facts;
  }

  //why a piece does more or less: item level, stats and effects
  function getFacts(step: Step, slots: SlotDiff[]) {
    const facts: ReactNode[] = [];
    const lefts = slots.map((s) => s.left).filter((s) => s.item != undefined);
    const rights = slots.map((s) => s.right).filter((s) => s.item != undefined);
    if (lefts.length > 0 && rights.length > 0) {
      const levels = averageLevel(lefts) - averageLevel(rights);
      if (levels != 0) {
        facts.push(<li key="ilvl"><b>{amount(levels)}</b> ilvl</li>);
      }
    }
    for (const [label, change] of changes.get(slotsKey(step.slots)) ?? []) {
      facts.push(
        <li key={label}>
          <b>{amount(change)}</b> {label}
        </li>
      );
    }
    facts.push(...getEffects(lefts, rights, "+"), ...getEffects(rights, lefts, "−"));

    const parts = step.parts ?? [];
    if (parts.length <= 1) {
      const only = parts[0]?.kind;
      if (only == "enchant" || (only == undefined && slots.some((s) => s.enchantChanged))) {
        facts.push(
          <li key="enchant" title={partTitle("enchant", slots)}>
            Enchant
          </li>
        );
      }
      if (only == "gems" || (only == undefined && slots.some((s) => s.gemsChanged))) {
        facts.push(
          <li key="gems" title={partTitle("gems", slots)}>
            Gems
          </li>
        );
      }
    }
    return facts;
  }

  //how the row's percent splits between the item, its enchant and its gems, under that percent
  function getParts(step: Step, slots: SlotDiff[]) {
    const parts = step.parts ?? [];
    if (parts.length <= 1) {
      return null;
    }
    const shown = toTenths(
      parts.map((p) => p.percent),
      tenths[steps.indexOf(step)]
    );
    return (
      <ul className="damage-parts">
        {parts.map((part, i) => (
          <li key={part.kind} title={partTitle(part.kind, slots)}>
            {partLabels[part.kind ?? ""] ?? part.kind} <b>{percentText(shown[i])}</b>
          </li>
        ))}
      </ul>
    );
  }

  //the equip and use effects one side has and the other does not
  function getEffects(mine: SideDiff[], theirs: SideDiff[], sign: string) {
    const other = new Set(theirs.flatMap((s) => (s.item?.spells ?? []).map((e) => e.spell?.id)));
    return mine.flatMap((side) =>
      (side.item?.spells ?? [])
        .filter((e) => e.spell?.id != undefined && !other.has(e.spell.id))
        .map((e) => {
          let label = "Equip effect";
          if (e.description?.startsWith("Use")) {
            label = "Use effect";
          }
          const spell = `spell=${e.spell!.id}`;
          return (
            <li key={`${sign}${side.item?.slot?.type}-${spell}-${side.ilvl}`}>
              {sign}{" "}
              <a href={wowheadUrl(spell)} data-wowhead={`${spell}&ilvl=${side.ilvl}`} data-wh-icon-size="none" data-wh-iconize-link="false">
                {label}
              </a>
            </li>
          );
        })
    );
  }

  function partTitle(kind: string | undefined, slots: SlotDiff[]): string | undefined {
    const names = (pick: (s: SlotDiff) => SideDiff) => {
      if (kind == "enchant") {
        return slots.map((s) => pick(s).enchantName).filter((n) => n != "").join(", ") || "None";
      }
      return slots.flatMap((s) => pick(s).gems.map((g) => g.name ?? "Empty")).join(", ") || "None";
    };
    if (kind != "enchant" && kind != "gems") {
      return undefined;
    }
    return `${names((s) => s.left)} / ${names((s) => s.right)}`;
  }
};

export default CompareDamage;
