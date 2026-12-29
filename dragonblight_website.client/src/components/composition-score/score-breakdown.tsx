import React from "react";
import { ClassColor } from "../../helpers/classColorHelper";
import { specIcon } from "../../helpers/classIconHelper";
import { getFlavor, wowheadUrl } from "../../helpers/game-flavor";
import { RowEffect, ScoreRow, SpecProfile, spellIdsFor } from "../../helpers/composition-score";
import { formatPoints } from "./score-format";

const effectClasses: Record<RowEffect, string> = { good: "good", neutral: "", slightlyBad: "bad", veryBad: "worst" };

function specLabel(spec: SpecProfile): string {
  return `${spec.specName} ${spec.className}`;
}

//A spec's icon beside its name in the class color
export const SpecName: React.FC<{ spec: SpecProfile; short?: boolean }> = (props) => {
  let name = specLabel(props.spec);
  if (props.short) {
    name = props.spec.specName;
  }
  return (
    <span className="comp-chip">
      <img src={specIcon(props.spec.className, props.spec.specName)} alt="" />
      <b style={{ color: ClassColor.get(props.spec.className) }}>{name}</b>
    </span>
  );
};

//Cuts a detail into its parts: "A · B", or a list of specs like "A, B and C"
function detailParts(detail: string, specs: Map<string, SpecProfile>): string[] {
  return detail.split(" · ").flatMap((part) => {
    const names = part.split(/, | and /);
    if (names.length > 1 && names.every((name) => specs.has(name))) {
      return names;
    }
    return [part];
  });
}

//Spells get their Wowhead icon and tooltip, specs their own icon, and anything else stays plain text.
//The page calls $WowheadPower.refreshLinks() after rendering, which adds the spell icons.
const RowDetail: React.FC<{ detail: string; specs: Map<string, SpecProfile> }> = (props) => {
  const spellIds = spellIdsFor(getFlavor());
  if (props.detail === "") {
    return null;
  }
  return (
    <>
      {detailParts(props.detail, props.specs).map((part, index) => {
        const spec = props.specs.get(part);
        if (spec !== undefined) {
          return <SpecName key={index} spec={spec} />;
        }
        const spellId = spellIds[part];
        if (spellId !== undefined) {
          return (
            <a
              key={`${index}-${spellId}`}
              className="comp-spell"
              href={wowheadUrl(`spell=${spellId}`)}
              target="_blank"
              rel="noopener noreferrer"
              data-wh-icon-size="small"
            >
              {part}
            </a>
          );
        }
        //the live data reads "Frost Death Knight 68.6% (35)", where the icon can stand in for the name
        const record = /^(.+) ([\d.]+%) (\(\d+\))$/.exec(part);
        if (record !== null) {
          const recordSpec = props.specs.get(record[1]);
          if (recordSpec !== undefined) {
            return (
              <span key={index} className="comp-chip">
                <img src={specIcon(recordSpec.className, recordSpec.specName)} alt={record[1]} title={record[1]} />
                {record[2]} <small>{record[3]}</small>
              </span>
            );
          }
        }
        //"Arms Warrior (best)"
        const noted = /^(.+) (\(.+\))$/.exec(part);
        if (noted !== null) {
          const notedSpec = props.specs.get(noted[1]);
          if (notedSpec !== undefined) {
            return <span key={index} className="comp-chip"><SpecName spec={notedSpec} /> <small>{noted[2]}</small></span>;
          }
        }
        return <span key={index}>{part}</span>;
      })}
    </>
  );
};

//Every factor, from most helpful to most harmful, and the ones that made no difference at the end
const ScoreBreakdown: React.FC<{ scoredRows: ScoreRow[]; neutralRows: ScoreRow[]; specs: SpecProfile[] }> = (props) => {
  const specs = new Map(props.specs.map((spec) => [specLabel(spec), spec]));
  let countText = `${props.scoredRows.length} factors`;
  if (props.scoredRows.length === 1) {
    countText = "1 factor";
  }
  return (
    <section className="comp-card">
      <div className="comp-top">
        <h2>Score breakdown</h2>
        <span>{countText}</span>
      </div>
      <div className="comp-row head" aria-hidden="true">
        <span className="comp-rank">#</span>
        <span className="comp-factor">Factor</span>
        <span className="comp-detail">Detail</span>
        <span className="comp-points">Points</span>
      </div>
      <ol>
        {props.scoredRows.map((row, index) => (
          <li key={row.label} className={`comp-row ${effectClasses[row.effect]}`} title={row.reason}>
            <span className="comp-rank">{index + 1}</span>
            <span className="comp-factor">{row.label}</span>
            <span className="comp-detail"><RowDetail detail={row.detail} specs={specs} /></span>
            <b className="comp-points">{formatPoints(row.points)}</b>
            <span className="comp-bar"><i style={{ width: `${Math.min(100, Math.abs(row.points) * 10)}%` }} /></span>
          </li>
        ))}
        {props.neutralRows.map((row) => (
          <li key={row.label} className="comp-row zero" title={row.reason}>
            <span className="comp-rank" />
            <span className="comp-factor">{row.label}</span>
            <span className="comp-detail"><RowDetail detail={row.detail} specs={specs} /></span>
            <b className="comp-points">0</b>
          </li>
        ))}
      </ol>
    </section>
  );
};

export default ScoreBreakdown;
