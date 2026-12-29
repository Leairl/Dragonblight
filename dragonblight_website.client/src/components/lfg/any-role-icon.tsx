import { SlotKind } from "./lfg-helpers";

//the "any healer" / "any DPS" slot of a composition, wherever one is shown: game artwork in a circle, so it stands
//apart from the square spec icons. .lfg-slot sets the size
export default function AnyRoleIcon({ kind }: { kind: SlotKind }) {
  let title = "Any DPS";
  let picture = "/Roles/any-dps.jpg";
  if (kind === "healer") {
    title = "Any healer";
    picture = "/Roles/any-healer.jpg";
  }
  return (
    <span className="lfg-slot lfg-slot-any" title={title}>
      <img src={picture} alt={title} />
    </span>
  );
}
