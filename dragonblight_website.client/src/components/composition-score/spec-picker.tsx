import React, { useState } from "react";
import { Popover } from "@radix-ui/themes";
import { ChevronDownIcon, UpdateIcon } from "@radix-ui/react-icons";
import { ClassColor } from "../../helpers/classColorHelper";
import { specIcon } from "../../helpers/classIconHelper";
import { SpecProfile } from "../../helpers/composition-score";

//One slot of the team. An empty slot is one big button, and a filled one has a small button to change it
const SpecPicker: React.FC<{ options: SpecProfile[]; selected?: SpecProfile; slotLabel: string; onSelect: (spec: SpecProfile) => void }> = (props) => {
  const [open, setOpen] = useState(false);
  const classNames = [...new Set(props.options.map((s) => s.className))].sort();
  const selected = props.selected;
  let placeholder = "Choose a damage spec";
  if (props.slotLabel === "Healer") {
    placeholder = "Choose a healer";
  }
  let trigger = (
    <button type="button" className="comp-slot empty">
      <span className="comp-slot-text">
        <b>{props.slotLabel}</b>
        <small>{placeholder}</small>
      </span>
      <ChevronDownIcon width="18" height="18" aria-hidden />
    </button>
  );
  if (selected !== undefined) {
    trigger = (
      <button type="button" className="comp-change" aria-label={`Change ${props.slotLabel}`}>
        <UpdateIcon width="16" height="16" aria-hidden />
      </button>
    );
  }

  const picker = (
    <Popover.Root open={open} onOpenChange={setOpen}>
      <Popover.Trigger>{trigger}</Popover.Trigger>
      <Popover.Content size="1" className="comp-picker">
        {classNames.map((className) => (
          <div key={className} className="comp-picker-class">
            <b style={{ color: ClassColor.get(className) }}>{className}</b>
            <div>
              {props.options.filter((s) => s.className === className).map((spec) => (
                <button
                  key={spec.specName}
                  type="button"
                  onClick={() => {
                    props.onSelect(spec);
                    setOpen(false);
                  }}
                >
                  <img src={specIcon(spec.className, spec.specName)} alt="" />
                  {spec.specName}
                </button>
              ))}
            </div>
          </div>
        ))}
      </Popover.Content>
    </Popover.Root>
  );

  //The picker keeps its place in both, so the focus stays on its button when the slot fills
  let slotClass = "comp-slot";
  let chosen: React.ReactNode = null;
  if (selected === undefined) {
    slotClass = "comp-slot-empty";
  } else {
    const color = ClassColor.get(selected.className);
    chosen = (
      <>
        <img src={specIcon(selected.className, selected.specName)} alt="" />
        <span className="comp-slot-text">
          <b style={{ color }}>{selected.specName} {selected.className}</b>
          <small>{selected.role}</small>
        </span>
      </>
    );
  }
  return (
    <div className={slotClass}>
      {chosen}
      {picker}
    </div>
  );
};

export default SpecPicker;
