import React, { useEffect, useState } from "react";
import { useSearchParams } from "react-router";
import { Dragonblight } from "../../clients/Dragonblight";
import { GameFlavor, getFlavor } from "../../helpers/game-flavor";
import MetaCard from "./meta-card";
import RichText from "./rich-text";
import ScoreBreakdown, { SpecName } from "./score-breakdown";
import { formatPoints } from "./score-format";
import ScoreTabs, { ScoreTab } from "./score-tabs";
import SpecPicker from "./spec-picker";
import { baseWeight, CompositionScore, scoreComposition, ScoreRow, SpecProfile, specsForFlavor, specSummary } from "../../helpers/composition-score";
import "./composition-score.css";
import { refreshWowheadLinks } from "../../helpers/wowhead-links";


const healerSlot = 2;
//The URL keeps each slot's pick, like ?dps1=Death+Knight:Unholy, so a refresh or a shared link shows the same team
const slotParams = ["dps1", "dps2", "healer"];
const partLabels = ["Spec base", "Synergy", "Live data"];
//the outline of the breakdown, shown until the team is picked
const previewFactors = ["Healing reduction", "Healer throughput", "Class buffs", "Total peel", "Purge", "Healer CC"];
const region = "us";
const bracket = "3v3";

interface AddsUpPart {
  label: string;
  points: number; //points of the 0-100 score this part adds or takes away
  title: string; //where the points come from, shown on hover
}

//Splits the 0-100 score into what each layer adds, so the parts sum to the score.
//Each raw part is scaled the same way as the score: as a share of the best comp's raw score.
function addsUpParts(result: CompositionScore): AddsUpPart[] {
  const averageRating = (result.baseContribution / baseWeight).toFixed(1);
  const parts = [
    { raw: result.baseContribution, title: `Average spec rating ${averageRating} of 100, contributes a maximum of ${Math.round(baseWeight * 100)}% to the total score.` },
    { raw: result.synergy, title: "How well the three specs fit together, from the breakdown below" },
    { raw: result.live, title: "Recent 3v3 win rates" },
  ];
  const points = parts.map((part) => {
    if (result.bestRawScore <= 0) {
      return 0;
    }
    return Math.round(part.raw / result.bestRawScore * 100);
  });
  //Rounding can leave the parts a point off the score, so the largest part takes up the difference
  const difference = result.score - points.reduce((sum, value) => sum + value, 0);
  let largest = 0;
  points.forEach((value, index) => {
    if (Math.abs(value) > Math.abs(points[largest])) {
      largest = index;
    }
  });
  points[largest] += difference;
  return parts.map((part, index) => ({ label: partLabels[index], points: points[index], title: part.title }));
}

//The score breakdown and cards for a full team: two damage specs and a healer
const ScoreResults: React.FC<{
  team: SpecProfile[];
  specs: SpecProfile[];
  flavor: GameFlavor;
  winRates?: Dragonblight.SpecWinRates;
  winRatesLoading: boolean;
}> = (props) => {
  const team = props.team;
  const specs = props.specs;
  const flavor = props.flavor;
  const result = scoreComposition(team, flavor, props.winRates?.specs);
  //Live data is shown in the breakdown and the meta card, so it stays out of both bullet lists
  const goodRows = result.rows.filter((row) => row.effect === "good" && row.label !== "Live data");
  //General points are always shown. The ones that name specific spells and teammates sit behind a details button.
  //Points that open with a spec's name come first, then the team-wide ones
  const specLabels = specs.map((s) => `${s.specName} ${s.className}`);
  //A named comp's explanation says more than "can line up heavy burst windows together", so it takes that bullet's place
  const namedComp = result.namedComp;
  const namedCompReplacesBurst = namedComp !== undefined && goodRows.some((row) => row.label === "Double burst" && !row.specific);
  const generalRows = goodRows.filter((row) => !row.specific).map((row) => {
    if (row.label === "Double burst" && namedComp !== undefined) {
      return { ...row, reason: namedComp.reason, bullets: [namedComp.reason] };
    }
    return row;
  });
  //Otherwise the named comp's explanation goes first in "more on why it works"
  let namedCompDetail: string | undefined;
  if (namedComp !== undefined && !namedCompReplacesBurst) {
    namedCompDetail = namedComp.reason;
  }
  const strengths = [
    ...generalRows.filter((row) => specLabels.some((label) => row.reason.startsWith(label))),
    ...generalRows.filter((row) => !specLabels.some((label) => row.reason.startsWith(label))),
  ];
  const strengthDetails = goodRows.filter((row) => row.specific);
  const warnings = result.rows.filter((row) => (row.effect === "slightlyBad" || row.effect === "veryBad") && row.label !== "Live data");
  //The breakdown lists rows from most helpful to most harmful, with the zero-point rows folded into one line
  //Rows about one class's own strengths count toward the score but aren't listed as attributes
  const attributeRows = result.rows.filter((row) => !row.classBenefit);
  const scoredRows = attributeRows.filter((row) => row.points !== 0).sort((a, b) => b.points - a.points);
  //a row with nothing to say doesn't apply to this team, like Duplicate DPS when no class is doubled, so it isn't listed
  const neutralRows = attributeRows.filter((row) => row.points === 0 && row.reason !== "");
  const addsUp = addsUpParts(result);
  //A named comp from the glossary replaces the plain shape, like "Double melee", under the tier
  let compName = result.archetype;
  if (result.namedComp !== undefined) {
    compName = result.namedComp.name;
  }

  //Wowhead's script only finds the buff links when told to, so it runs after every render
  useEffect(() => {
    refreshWowheadLinks();
  });

  function bulletItems(rows: ScoreRow[]) {
    return rows.flatMap((row) => row.bullets.map((bullet, index) => <li key={`${row.label}-${index}`}><RichText text={bullet} specs={specs} /></li>));
  }

  let works = (
    <ul className="comp-points-list">
      {bulletItems(strengths)}
      {namedCompDetail !== undefined && <li><RichText text={namedCompDetail} specs={specs} /></li>}
      {bulletItems(strengthDetails)}
    </ul>
  );
  if (strengths.length === 0 && strengthDetails.length === 0 && namedCompDetail === undefined) {
    works = <p className="comp-points-list">Nothing stands out</p>;
  }
  const tabs: ScoreTab[] = [{ key: "works", title: "Why it works", content: works }];
  if (warnings.length > 0) {
    tabs.push({ key: "warnings", title: "Watch out", content: <ul className="comp-points-list">{bulletItems(warnings)}</ul> });
  }
  tabs.push({
    key: "specs",
    title: "Each spec",
    content: (
      <div className="comp-each">
        {team.map((spec, slot) => (
          <div key={slot}>
            <SpecName spec={spec} />
            <p><RichText text={specSummary(spec)} specs={specs} /></p>
          </div>
        ))}
      </div>
    ),
  });

  return (
    <>
      <div className="comp-sum">
        <div className="comp-total">
          <div className="comp-number">{result.score}<small>/ 100</small></div>
          <div className="comp-tier">
            <b>Tier {result.tier}</b>
            {compName}
          </div>
        </div>
        <dl className="comp-parts">
          {addsUp.map((part) => (
            <div key={part.label} title={part.title}>
              <dt>{part.label}</dt>
              <dd>{formatPoints(part.points)}</dd>
            </div>
          ))}
        </dl>
      </div>
      <div className="comp-columns">
        <ScoreBreakdown scoredRows={scoredRows} neutralRows={neutralRows} specs={specs} />
        <MetaCard specScores={result.specScores} flavor={flavor} winRates={props.winRates} loading={props.winRatesLoading} />
      </div>
      <ScoreTabs tabs={tabs} />
    </>
  );
};

//Where the results will be, until all three slots are picked
const ScorePreview: React.FC<{ slotLabels: string[] }> = (props) => {
  return (
    <div aria-hidden="true">
      <div className="comp-sum">
        <div className="comp-number"><i>&ndash;</i><small>/ 100</small></div>
        <dl className="comp-parts">
          {partLabels.map((label) => (
            <div key={label}>
              <dt>{label}</dt>
              <dd><span className="comp-blank" /></dd>
            </div>
          ))}
        </dl>
      </div>
      <div className="comp-columns preview">
        <section className="comp-card">
          <div className="comp-top"><h2>Score breakdown</h2></div>
          {previewFactors.map((label) => (
            <div key={label} className="comp-row">
              <span />
              <span className="comp-factor">{label}</span>
              <span className="comp-detail" />
              <span />
              <span className="comp-blank" />
            </div>
          ))}
        </section>
        <section className="comp-card">
          <div className="comp-top"><h2>Base scores</h2></div>
          <table className="comp-base">
            <tbody>
              {props.slotLabels.map((label) => (
                <tr key={label}>
                  <td>{label}</td>
                  <td><span className="comp-blank" /></td>
                  <td />
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      </div>
    </div>
  );
};

//Pick two damage specs and a healer to see how the composition scores. The rules are in helpers/composition-score.ts.
//The last slot only offers healers, so a team always has exactly one. Every slot starts empty, and the score shows
//once all three are picked.
function CompositionScoreContent() {
  const flavor = getFlavor();
  const specs = specsForFlavor(flavor);
  const damageSpecs = specs.filter((s) => s.role !== "Healer");
  const healerSpecs = specs.filter((s) => s.role === "Healer");
  const [params, setParams] = useSearchParams();
  //A pick only counts if it names a spec the slot offers on this flavor, so an old or edited link just leaves the slot empty
  const team = slotParams.map((param, slot) => {
    const value = params.get(param);
    if (value === null) {
      return undefined;
    }
    return slotOptions(slot).find((s) => `${s.className}:${s.specName}` === value);
  });
  const [winRates, setWinRates] = useState<Dragonblight.SpecWinRates>();
  const [winRatesLoading, setWinRatesLoading] = useState(true);
  const picked = team.filter((spec): spec is SpecProfile => spec !== undefined);

  //Recent 3v3 win rates feed the score's live data and the meta card
  useEffect(() => {
    let cancelled = false;
    new Dragonblight.LeaderboardAnalyticsClient()
      .getSpecWinRates(region, bracket)
      .then((data) => {
        if (!cancelled) {
          setWinRates(data ?? undefined);
        }
      })
      .catch(() => {
        if (!cancelled) {
          setWinRates(undefined);
        }
      })
      .finally(() => {
        if (!cancelled) {
          setWinRatesLoading(false);
        }
      });
    return () => {
      cancelled = true;
    };
  }, [flavor]);

  //replace keeps each pick out of the back button's history
  function selectSpec(slot: number, spec: SpecProfile) {
    const next = new URLSearchParams(params);
    next.set(slotParams[slot], `${spec.className}:${spec.specName}`);
    setParams(next, { replace: true });
  }

  function slotLabel(slot: number): string {
    if (slot === healerSlot) {
      return "Healer";
    }
    return `DPS ${slot + 1}`;
  }

  function slotOptions(slot: number): SpecProfile[] {
    if (slot === healerSlot) {
      return healerSpecs;
    }
    return damageSpecs;
  }

  let results = <ScorePreview slotLabels={slotParams.map((_param, slot) => slotLabel(slot))} />;
  if (picked.length === team.length) {
    results = <ScoreResults team={picked} specs={specs} flavor={flavor} winRates={winRates} winRatesLoading={winRatesLoading} />;
  }

  return (
    <div className="comp-page">
      <h1>Composition Viability Score</h1>
      <div className="comp-strip">
        {team.map((spec, slot) => (
          <SpecPicker key={slot} options={slotOptions(slot)} selected={spec} slotLabel={slotLabel(slot)} onSelect={(next) => selectSpec(slot, next)} />
        ))}
      </div>
      {results}
    </div>
  );
}

//Comp Score is retail only for now. MoP Classic's spec table hasn't been tuned, so the page says so instead.
//This sits outside the page itself, which uses hooks that can't be skipped.
function CompositionScorePage() {
  if (getFlavor() !== "retail") {
    return (
      <div className="comp-page">
        <h1>Composition Viability Score</h1>
        <div className="comp-card">Retail only</div>
      </div>
    );
  }
  return <CompositionScoreContent />;
}

export default CompositionScorePage;
