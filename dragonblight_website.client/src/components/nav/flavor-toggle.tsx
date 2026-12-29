import { useState } from "react";
import { useLocation } from "react-router";
import * as DropdownMenu from "@radix-ui/react-dropdown-menu";
import { ChevronDownIcon } from "@radix-ui/react-icons";
import { GameFlavor, getFlavor, setFlavor } from "../../helpers/game-flavor";

interface FlavorOption {
  flavor: GameFlavor;
  name: string;
  icon: string; //transparent PNG in public/GameVersions
}

const options: FlavorOption[] = [
  { flavor: "retail", name: "World of Warcraft", icon: "/GameVersions/retail.png" },
  { flavor: "classic", name: "Mists of Pandaria", icon: "/GameVersions/mop.png" },
  { flavor: "forever", name: "WoW Forever", icon: "/GameVersions/forever.png" },
];

//The game logo. Until its PNG exists it shows an empty rounded box, so the layout doesn't shift.
function FlavorIcon({ src, size }: { src: string; size: string }) {
  const [missing, setMissing] = useState(false);
  if (missing) {
    return <span className={size + " flex-none rounded-full border border-gray-700"}></span>;
  }
  return <img className={size + " flex-none object-contain"} src={src} alt="" onError={() => setMissing(true)} />;
}

// Switches the site between Retail, MoP Classic and WoW: Forever.
function FlavorToggle() {
  const current = getFlavor();
  // basename has already stripped the flavor, so this is the path to carry across.
  const { pathname } = useLocation();

  let selected = options[0];
  for (const option of options) {
    if (option.flavor === current) {
      selected = option;
    }
  }

  return (
    <DropdownMenu.Root modal={false}>
      <DropdownMenu.Trigger asChild>
        <button type="button" className="version-button" aria-label={"Game version, " + selected.name} title={selected.name}>
          <FlavorIcon src={selected.icon} size="h-[28px] w-[28px]" />
          <ChevronDownIcon className="version-arrow" />
        </button>
      </DropdownMenu.Trigger>
      <DropdownMenu.Portal>
        <DropdownMenu.Content align="start" sideOffset={12} alignOffset={-11} collisionPadding={8} className="version-menu">
          {options.map((option) => (
            <DropdownMenu.Item
              key={option.flavor}
              className="version-item"
              aria-current={option.flavor === current}
              onSelect={() => setFlavor(option.flavor, pathname)}
            >
              <FlavorIcon src={option.icon} size="h-[28px] w-[28px]" />
              <span>{option.name}</span>
            </DropdownMenu.Item>
          ))}
        </DropdownMenu.Content>
      </DropdownMenu.Portal>
    </DropdownMenu.Root>
  );
}

export default FlavorToggle;
