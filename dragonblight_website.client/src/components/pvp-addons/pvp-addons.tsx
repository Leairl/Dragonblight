import { Link } from "react-router";
import { Dialog } from "@radix-ui/themes";
import { Cross2Icon, GearIcon } from "@radix-ui/react-icons";
import { getFlavor } from "../../helpers/game-flavor";
import { PvpAddon, addonSections, addonsUpdated, pvpAddons } from "./addon-list";
import "../home-page/home-section.css";
import "./pvp-addons.css";

function iconUrl(addon: PvpAddon): string {
  return `https://wow.zamimg.com/images/wow/icons/large/${addon.icon}.jpg`;
}

//the page with every addon shows the commands in its lists, so it leaves them out here
function SetupDialog({ addons = [] }: { addons?: PvpAddon[] }) {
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
        {addons.length > 0 && (
          <ul className="addon-setup-commands">
            {addons.map((addon) => (
              <li key={addon.name}>
                <img src={iconUrl(addon)} alt="" width={28} height={28} />
                <a href={addon.url} target="_blank" rel="noopener noreferrer">{addon.name}</a>
                <code>{addon.command}</code>
              </li>
            ))}
          </ul>
        )}
      </Dialog.Content>
    </Dialog.Root>
  );
}

function AddonTile({ addon }: { addon: PvpAddon }) {
  return (
    <a className="home-tile db-card" href={addon.url} target="_blank" rel="noopener noreferrer">
      <img className="home-tile-image" src={iconUrl(addon)} alt="" width={44} height={44} loading="lazy" />
      <div className="home-tile-body">
        <div className="home-tile-meta">
          <span className="home-tile-source">{addon.label}</span>
        </div>
        <h3 className="home-tile-title">{addon.name}</h3>
        <p className="home-tile-text">{addon.summary}</p>
      </div>
    </a>
  );
}

/** The home page's section: a few favorites, with a link to all of them. */
export default function PvpAddons() {
  const addons = pvpAddons[getFlavor()];

  return (
    <section className="home-section" aria-labelledby="pvp-addons-heading">
      <header className="home-section-header">
        <h2 className="home-section-heading" id="pvp-addons-heading">WoW PvP Addons</h2>
        <div className="home-section-actions">
          <SetupDialog addons={addons} />
          <Link className="addon-setup-button" to="/addons" aria-label="See all addons">See all</Link>
        </div>
      </header>
      <div className="home-tiles">
        {addons.map((addon) => <AddonTile key={addon.name} addon={addon} />)}
      </div>
    </section>
  );
}

//read and written in UTC, so the day is the same in every time zone
function updatedText(): string {
  return new Date(addonsUpdated).toLocaleDateString("en-US", { year: "numeric", month: "long", day: "numeric", timeZone: "UTC" });
}

function AddonEntry({ addon }: { addon: PvpAddon }) {
  return (
    <a className="addon-entry" href={addon.url} target="_blank" rel="noopener noreferrer">
      <img src={iconUrl(addon)} alt="" width={36} height={36} loading="lazy" />
      <h3 className="addon-entry-name">{addon.name}</h3>
      <p className="addon-entry-text">{addon.summary}</p>
      {addon.command !== "" && <code>{addon.command}</code>}
    </a>
  );
}

/** Every addon for this version of the game, in a list for each type. */
export function AllAddonsPage() {
  const flavor = getFlavor();
  return (
    <div className="all-addons home-section">
      <header className="addons-header">
        <div className="addons-title">
          <h1>WoW PvP Addons</h1>
          <p>Updated <time dateTime={addonsUpdated}>{updatedText()}</time></p>
        </div>
        <SetupDialog />
      </header>
      {addonSections.map((section) => {
        const addons = section.addons.filter((addon) => addon.flavors.includes(flavor));
        if (addons.length === 0) {
          return null;
        }
        return (
          <section className="addon-group" key={section.name} aria-label={section.name}>
            <h2 className="addon-group-heading">{section.name}</h2>
            <ul className="addon-list db-card">
              {addons.map((addon) => <li key={addon.name}><AddonEntry addon={addon} /></li>)}
            </ul>
          </section>
        );
      })}
    </div>
  );
}
