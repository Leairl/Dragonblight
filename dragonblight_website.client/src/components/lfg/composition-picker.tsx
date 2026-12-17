import { CSSProperties, DragEvent, useState } from "react";
import { Flex, IconButton, Text } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { ANY_DPS, ANY_HEALER, classColor, compLabel, slotKind, slotLabel, slotsFor, specsOfKind, SlotKind } from "./lfg-helpers";
import { CompChip, SlotIcon } from "./lfg-posting-card";

const MAX_COMPS = 50;
const DRAG_TYPE = "text/x-lfg-slot";
const kindTitle: Record<SlotKind, string> = { healer: "Healers", dps: "DPS" };
const kindName: Record<SlotKind, string> = { healer: "Healer", dps: "DPS" };

function compKey(comp: string[]): string {
  return [...comp].sort().join("+");
}

//the compositions a player would play: tap (or drag) the specs you want beside you into the empty slots; a full
//composition is added on its own, and the slots empty for the next one
export default function CompositionPicker({ catalog, bracket, role, comps, onChange, you }: {
  catalog: Dragonblight.LfgCatalogDto | null;
  bracket: Dragonblight.LfgBracket;
  role: Dragonblight.LfgRole | undefined;
  comps: string[][];
  onChange: (comps: string[][]) => void;
  //the poster's own class and spec, shown as the first slot
  you: { className: string; spec: string };
}) {
  const slots = slotsFor(bracket, role);
  const [draft, setDraft] = useState<string[]>([]);
  const [notice, setNotice] = useState<string | null>(null);
  //the draft follows the shape: a slot whose kind changed starts empty again
  const filled = slots.map((kind, i) => {
    const value = draft[i] ?? "";
    if (value && slotKind(catalog, value) !== kind) {
      return "";
    }
    return value;
  });
  const full = comps.length >= MAX_COMPS;

  //puts a spec in a slot; with every slot filled the composition is added
  function place(index: number, value: string) {
    const next = filled.map((v, j) => {
      if (j === index) {
        return value;
      }
      return v;
    });
    if (!next.every(Boolean)) {
      setNotice(null);
      setDraft(next);
      return;
    }
    setDraft([]);
    if (comps.some((c) => compKey(c) === compKey(next))) {
      setNotice(`You already have ${compLabel(next)}.`);
      return;
    }
    setNotice(null);
    onChange([...comps, next]);
  }

  //a tapped spec goes in the first empty slot of its kind, or replaces the last one of its kind when all are taken
  function tap(value: string) {
    if (full) {
      return;
    }
    const kind = slotKind(catalog, value);
    let index = slots.findIndex((k, i) => k === kind && !filled[i]);
    if (index < 0) {
      index = slots.lastIndexOf(kind);
    }
    if (index >= 0) {
      place(index, value);
    }
  }

  function clear(index: number) {
    setDraft(filled.map((v, j) => {
      if (j === index) {
        return "";
      }
      return v;
    }));
  }

  if (slots.length === 0) {
    return null;
  }
  const kinds = slots.filter((k, i) => slots.indexOf(k) === i);

  return (
    <Flex direction="column" gap="3">
      {comps.length > 0 && (
        <ul className="flex flex-wrap gap-2">
          {comps.map((c, i) => (
            <li key={compKey(c)} className="flex items-center gap-1">
              <CompChip catalog={catalog} comp={c} />
              <IconButton type="button" size="1" variant="ghost" color="gray" aria-label={`Remove ${compLabel(c)}`}
                onClick={() => onChange(comps.filter((_, j) => j !== i))}>✕</IconButton>
            </li>
          ))}
        </ul>
      )}

      <div className="lfg-builder">
        <Flex align="center" gap="1" wrap="wrap">
          <YouSlot catalog={catalog} you={you} />
          {slots.map((kind, i) => (
            <DropSlot key={`${bracket}-${role}-${i}`} catalog={catalog} kind={kind} value={filled[i]}
              onDrop={(v) => place(i, v)} onClear={() => clear(i)} />
          ))}
          {full && <Text size="1" color="gray">That's the most compositions a posting can have.</Text>}
        </Flex>
        {notice && <Text as="div" size="1" color="amber" mt="2">{notice}</Text>}

        {kinds.map((kind) => (
          <div key={kind} className="mt-3">
            <Text as="div" size="1" weight="medium" color="gray" mb="1">{kindTitle[kind]}</Text>
            <div className="flex flex-wrap items-center gap-x-2.5 gap-y-1.5">
              <PaletteAny kind={kind} disabled={full} onPick={tap} />
              {specsOfKind(catalog, kind).map((c) => (
                <div key={c.className} className="lfg-palette-class"
                  style={{ "--slot-color": classColor(catalog, c.className) } as CSSProperties}>
                  {c.specs.map((s) => (
                    <PaletteSpec key={s.key} value={s.key} className={c.className} spec={s.spec} disabled={full} onPick={tap} />
                  ))}
                </div>
              ))}
            </div>
          </div>
        ))}
      </div>
    </Flex>
  );
}

function startDrag(e: DragEvent, value: string) {
  e.dataTransfer.setData(DRAG_TYPE, value);
  e.dataTransfer.effectAllowed = "copy";
}

function PaletteSpec({ value, className, spec, disabled, onPick }: {
  value: string;
  className: string;
  spec: string;
  disabled: boolean;
  onPick: (value: string) => void;
}) {
  const label = `${spec} ${className}`;
  return (
    <button type="button" className="lfg-palette-spec" disabled={disabled} draggable={!disabled}
      onDragStart={(e) => startDrag(e, value)} onClick={() => onPick(value)} title={label} aria-label={`Add ${label}`}>
      <img src={specIcon(className, spec)} alt="" loading="lazy" onError={(e) => { e.currentTarget.src = classIcon(className); }} />
    </button>
  );
}

function PaletteAny({ kind, disabled, onPick }: { kind: SlotKind; disabled: boolean; onPick: (value: string) => void }) {
  let value = ANY_DPS;
  if (kind === "healer") {
    value = ANY_HEALER;
  }
  const label = `Any ${kindName[kind]}`;
  return (
    <button type="button" className="lfg-palette-any" disabled={disabled} draggable={!disabled}
      onDragStart={(e) => startDrag(e, value)} onClick={() => onPick(value)} title={label} aria-label={`Add ${label}`}>
      Any
    </button>
  );
}

//one slot of the composition being built: drop a spec on it, or tap a filled one to empty it
function DropSlot({ catalog, kind, value, onDrop, onClear }: {
  catalog: Dragonblight.LfgCatalogDto | null;
  kind: SlotKind;
  value: string;
  onDrop: (value: string) => void;
  onClear: () => void;
}) {
  const [over, setOver] = useState(false);

  function accepts(e: DragEvent) {
    return e.dataTransfer.types.includes(DRAG_TYPE);
  }
  function dragOver(e: DragEvent) {
    if (accepts(e)) {
      e.preventDefault();
      e.dataTransfer.dropEffect = "copy";
      setOver(true);
    }
  }
  function drop(e: DragEvent) {
    e.preventDefault();
    setOver(false);
    const dropped = e.dataTransfer.getData(DRAG_TYPE);
    if (dropped && slotKind(catalog, dropped) === kind) {
      onDrop(dropped);
    }
  }

  let className = "lfg-drop-slot";
  if (over) {
    className += " over";
  }
  if (!value) {
    return (
      <span className={className} onDragOver={dragOver} onDragLeave={() => setOver(false)} onDrop={drop}
        title={`Open ${kindName[kind]} slot`} aria-label={`Open ${kindName[kind]} slot`}>
        +
      </span>
    );
  }
  return (
    <button type="button" className={`${className} filled`} onDragOver={dragOver} onDragLeave={() => setOver(false)} onDrop={drop}
      onClick={onClear} title={`${slotLabel(value)} (tap to remove)`} aria-label={`Remove ${slotLabel(value)}`}>
      <SlotIcon catalog={catalog} slot={value} />
    </button>
  );
}

//the poster's own slot, first in every composition: just their spec's icon
function YouSlot({ catalog, you }: { catalog: Dragonblight.LfgCatalogDto | null; you: { className: string; spec: string } }) {
  return (
    <span className="lfg-drop-slot you" style={{ "--slot-color": classColor(catalog, you.className) } as CSSProperties}
      title={`You: ${you.spec} ${you.className}`}>
      <img className="lfg-slot" src={specIcon(you.className, you.spec)} alt={`You: ${you.spec} ${you.className}`}
        onError={(e) => { e.currentTarget.src = classIcon(you.className); }} />
    </span>
  );
}
