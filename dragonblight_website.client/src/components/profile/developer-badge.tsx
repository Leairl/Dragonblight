import TapPopover from "../tap-popover/tap-popover";

// The badge in the header of every character on a developer's account.
function DeveloperBadge() {
  return (
    <TapPopover
      side="top"
      triggerClassName="cursor-default"
      trigger={
        <img
          className="my-1"
          src="/Badges/developer.png"
          alt="Developer of Dragonblight"
          height="34px"
          width="34px"
          style={{ maxHeight: "34px", maxWidth: "34px" }}
        ></img>
      }
    >
      Developer of Dragonblight
    </TapPopover>
  );
}

export default DeveloperBadge;
