import TapPopover from "../tap-popover/tap-popover";

// The badge in the header of every character on a supporter's account.
function SupporterBadge() {
  return (
    <TapPopover
      side="top"
      triggerClassName="supporter-badge cursor-default"
      trigger={
        <img
          className="my-1"
          src="/Badges/supporter.png"
          alt="Supporter of Dragonblight"
          height="34px"
          width="34px"
          style={{ maxHeight: "34px", maxWidth: "34px" }}
        ></img>
      }
    >
      Supporter of Dragonblight
    </TapPopover>
  );
}

export default SupporterBadge;
