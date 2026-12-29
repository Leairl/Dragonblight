import { Dialog } from "@radix-ui/themes";
import { Cross2Icon, GearIcon } from "@radix-ui/react-icons";
import { getFlavor } from "../../helpers/game-flavor";
import { PvpAddon, pvpAddons } from "./addon-list";
import "../home-page/home-section.css";
import "./pvp-addons.css";

function iconUrl(addon: PvpAddon): string {
  return `https://wow.zamimg.com/images/wow/icons/large/${addon.icon}.jpg`;
}

function SetupDialog({ addons }: { addons: PvpAddon[] }) {
  return (
    <Dialog.Root>
      <Dialog.Trigger>
        <button type="button" className="addon-setup-button">
          <GearIcon aria-hidden />
          How to setup
        </button>
      </Dialog.Trigger>
      <Dialog.Content className="addon-setup" maxWidth="460px" aria-describedby={undefined}>
        <div className="addon-setup-header">
          <Dialog.Title mb="0" size="5">Addon setup</Dialog.Title>
          <Dialog.Close>
            <button type="button" className="addon-setup-close" aria-label="Close"><Cross2Icon width={18} height={18} /></button>
          </Dialog.Close>
        </div>
        <ol className="addon-setup-steps">
          <li>
            Get the <a href="https://www.curseforge.com/download/app" target="_blank" rel="noopener noreferrer">CurseForge app</a>
          </li>
          <li>Search for the addon and install it</li>
          <li>At character select, open AddOns and enable it</li>
          <li>In game, type its command in chat</li>
        </ol>
        <ul className="addon-setup-commands">
          {addons.map((addon) => (
            <li key={addon.name}>
              <img src={iconUrl(addon)} alt="" width={28} height={28} />
              <a href={addon.url} target="_blank" rel="noopener noreferrer">{addon.name}</a>
              <code>{addon.command}</code>
            </li>
          ))}
        </ul>
      </Dialog.Content>
    </Dialog.Root>
  );
}

export default function PvpAddons() {
  const addons = pvpAddons[getFlavor()];
  if (addons.length === 0) {
    return null;
  }

  return (
    <section className="home-section" aria-labelledby="pvp-addons-heading">
      <header className="home-section-header">
        <h2 className="home-section-heading" id="pvp-addons-heading">WoW PvP Addons</h2>
        <div className="home-section-actions">
          <SetupDialog addons={addons} />
        </div>
      </header>
      <div className="home-tiles">
        {addons.map((addon) => (
          <a className="home-tile db-card" key={addon.name} href={addon.url} target="_blank" rel="noopener noreferrer">
            <img className="home-tile-image" src={iconUrl(addon)} alt="" width={44} height={44} loading="lazy" />
            <div className="home-tile-body">
              <div className="home-tile-meta"><span className="home-tile-source">{addon.label}</span></div>
              <h3 className="home-tile-title">{addon.name}</h3>
              <p className="home-tile-text">{addon.summary}</p>
            </div>
          </a>
        ))}
      </div>
    </section>
  );
}
