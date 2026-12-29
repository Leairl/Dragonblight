import { MouseEvent, ReactNode, useState } from "react";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { bracketLabel, classColor, signInHref } from "./lfg-helpers";
import { ActiveLabel, CopyBattleTag, Partners, RegionMark } from "./posting-parts";
import LfgPlayerCard from "./lfg-player-card";
import { plainRealmName } from "../../helpers/realmNameHelper";

//postings as a table: the character, its ratings in both brackets, who they want to play with, and the BattleTag to
//copy. A row opens the player card, which has the rest: note, voice, schedule and this season's record.
//action: what a row has at its end in place of the BattleTag
export default function PostingTable({ postings, catalog, loading, action }: {
  postings: Dragonblight.LfgPostingDto[];
  catalog: Dragonblight.LfgCatalogDto | null;
  loading?: boolean;
  action?: (posting: Dragonblight.LfgPostingDto) => ReactNode;
}) {
  const [open, setOpen] = useState<Dragonblight.LfgPostingDto | null>(null);
  let className = "lfg-table";
  if (loading) {
    className += " loading";
  }
  if (action) {
    className += " has-actions";
  }
  return (
    <>
      <div className="lfg-table-box">
        <div className={className} role="table">
          <div className="lfg-row lfg-row-head" role="row">
            <span className="lfg-cell-who" role="columnheader">Character</span>
            <span className="lfg-cell-3v3" role="columnheader">3v3</span>
            <span className="lfg-cell-2v2" role="columnheader">2v2</span>
            <span className="lfg-cell-for" role="columnheader">Looking for</span>
            <span className="lfg-cell-active" role="columnheader">Active</span>
            <span className="lfg-cell-end" role="columnheader" aria-label="Contact" />
          </div>
          {postings.map((p) => (
            <Row key={p.id} posting={p} catalog={catalog} onOpen={() => setOpen(p)}>
              {action?.(p)}
              {!action && <Contact posting={p} />}
            </Row>
          ))}
        </div>
      </div>
      <LfgPlayerCard posting={open} catalog={catalog} onClose={() => setOpen(null)} />
    </>
  );
}

function Row({ posting, catalog, onOpen, children }: {
  posting: Dragonblight.LfgPostingDto;
  catalog: Dragonblight.LfgCatalogDto | null;
  onOpen: () => void;
  children: ReactNode;
}) {
  const c = posting.character;
  return (
    <div className="lfg-row lfg-row-open" role="row" onClick={onOpen}>
      <div className="lfg-cell-who" role="cell">
        <Character className={c.className} spec={posting.spec} realm={c.realmName} region={c.region}
          name={(
            <button type="button" className="lfg-name" style={{ color: classColor(catalog, c.className) }}
              onClick={(e) => { e.stopPropagation(); onOpen(); }}>
              {c.name}
            </button>
          )}
          tag={posting.example && <span className="lfg-example-tag">Example</span>} />
      </div>
      <div className="lfg-cell-3v3" role="cell"><Ratings current={c.rating3v3} best={c.best3v3} /></div>
      <div className="lfg-cell-2v2" role="cell"><Ratings current={c.rating2v2} best={c.best2v2} /></div>
      <div className="lfg-cell-for" role="cell">
        <b>{bracketLabel(posting.bracket)}</b>
        <div className="min-w-0 flex-1"><Partners posting={posting} catalog={catalog} /></div>
      </div>
      <div className="lfg-cell-active" role="cell"><ActiveLabel at={posting.lastActiveAt} /></div>
      <div className="lfg-cell-end" role="cell" onClick={(e: MouseEvent) => e.stopPropagation()}>{children}</div>
    </div>
  );
}

//the spec's icon, the character's name and what they play: the first cell of every LFG table
export function Character({ className, spec, level, realm, region, name, tag }: {
  className: string;
  spec?: string;
  level?: number;
  realm: string;
  region: string;
  name: ReactNode;
  tag?: ReactNode;
}) {
  let icon = classIcon(className);
  let plays = className;
  if (spec) {
    icon = specIcon(className, spec);
    plays = `${spec} ${className}`;
  }
  if (level) {
    plays = `${level} ${plays}`;
  }
  return (
    <div className="lfg-character">
      <img src={icon} alt="" loading="lazy" onError={(e) => { e.currentTarget.src = classIcon(className); }} />
      <div>
        <div className="lfg-character-name">{name}<RegionMark region={region} />{tag}</div>
        <div className="lfg-character-sub">{plays} · {plainRealmName(realm)}</div>
      </div>
    </div>
  );
}

//this season's rating with the best one under it; a dash for one that isn't there
export function Ratings({ current, best }: { current: number; best: number }) {
  return (
    <span className="lfg-ratings">
      <b title="Current rating">{current || "–"}</b>
      <small title="Highest rating of the class on the account">{best || "–"}</small>
    </span>
  );
}

//only signed-in players get BattleTags, and the example has nobody behind it
function Contact({ posting }: { posting: Dragonblight.LfgPostingDto }) {
  if (posting.example) {
    return null;
  }
  if (!posting.battleTag) {
    return <a href={signInHref()} className="lfg-text-link">Sign in</a>;
  }
  return <CopyBattleTag battleTag={posting.battleTag} short />;
}
