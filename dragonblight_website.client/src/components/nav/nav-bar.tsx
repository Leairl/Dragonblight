import DragonLogo from "../dragon-logo/dragon-logo";
import { ReactNode } from "react";
import * as NavigationMenu from "@radix-ui/react-navigation-menu";
import { Theme } from "@radix-ui/themes";
import * as Dialog from "@radix-ui/react-dialog";
import { DiscordLogoIcon } from "@radix-ui/react-icons";
import ProfileIcon from "../account/profile-icon";
import { Link, useLocation } from "react-router";
import "./nav-bar.css";
import FlavorToggle from "./flavor-toggle";
import DialogCloseButton from "../dialog-close-button/dialog-close-button";
import { flavorHref, getFlavor } from "../../helpers/game-flavor";
import { battleName, useSharedMe } from "../lfg/lfg-helpers";

const discordUrl = "https://discord.gg/3P9em5bKQb";

interface NavTab {
  label: string;
  to: string;
  match: string; //the path the tab is active under. Home only matches "/" itself
  isNew?: boolean;
  retailOnly?: boolean; //hidden on MoP Classic for now
}

const tabs: NavTab[] = [
  { label: "Home", to: "/", match: "/" },
  { label: "Rankings", to: "/rankings", match: "/rankings" },
  { label: "Guilds", to: "/guild-rankings", match: "/guild" }, //a guild's own page is under it too
  { label: "Activity", to: "/activity", match: "/activity" },
  { label: "Cutoffs", to: "/cutoffs", match: "/cutoffs" },
  { label: "Stats", to: "/class-stats/us/3v3", match: "/class-stats" },
  { label: "Comp Score", to: "/composition-score", match: "/composition-score", isNew: true, retailOnly: true },
  { label: "LFG", to: "/lfg", match: "/lfg", isNew: true },
];

//Forever has no ladders, so it gets its own short list: home and the ruleset stats page
const foreverTabs: NavTab[] = [
  { label: "Home", to: "/", match: "/" },
  { label: "Stats", to: "/stats", match: "/stats" },
];

function isActive(tab: NavTab, pathname: string): boolean {
  if (tab.match === "/") {
    return pathname === "/";
  }
  return pathname.startsWith(tab.match);
}

//the player's Battle.net name once they're signed in, "Sign in" before
function AccountLabel() {
  const me = useSharedMe();
  if (me?.signedIn) {
    return <>{battleName(me.battleTag)}</>;
  }
  return <>Sign in</>;
}

//the Account button beside Discord: who's signed in, or the way to sign up and log in
function AccountButton() {
  const me = useSharedMe();
  let title = "Sign up or log in with Battle.net";
  if (me?.signedIn) {
    title = `Signed in as ${me.battleTag}`;
  }
  return (
    <Link
      to="/account"
      className="desktop-nav-menu min-w-0 items-center gap-2 h-9 rounded-[var(--db-radius-sm)] pl-[5px] pr-3 text-[13px] font-medium leading-none text-white/90 bg-white/[0.04] border border-[color:var(--db-border-strong)] hover:bg-white/[0.08] hover:text-white transition-colors"
      aria-label={title}
      title={title}
    >
      <ProfileIcon url={me?.avatarUrl} size={26} />
      <span className="max-w-[10rem] truncate leading-normal"><AccountLabel /></span>
    </Link>
  );
}

//One link in the phone menu. A plain link, so the page reloads and the menu closes with it
function MobileLink({ href, active, children }: { href: string; active?: boolean; children: ReactNode }) {
  let current: "page" | undefined;
  if (active) {
    current = "page";
  }
  return (
    <li>
      <a className="mobile-nav-link" href={href} aria-current={current}>
        <span className="nav-label">{children}</span>
      </a>
    </li>
  );
}

//One row: the logo and version slider with the page tabs right after them, and the account and Discord buttons on
//the far right. Narrow screens swap the tabs and buttons for the menu button.
function NavBar() {
  //basename has already stripped the flavor, so this is the page's own path
  const { pathname } = useLocation();
  const isRetail = getFlavor() === "retail";
  //Forever only has its landing page so far; the ladder pages have no Forever data
  const isForever = getFlavor() === "forever";
  let shownTabs = tabs.filter((tab) => isRetail || !tab.retailOnly);
  if (isForever) {
    shownTabs = foreverTabs;
  }
  return (
    //asChild: the header has to be the page wrapper's own child, or sticky would stop at the theme's box
    <Theme radius="none" asChild>
      <header className="site-nav">
        <div className="site-nav-row">
          <div className="flex flex-none items-center">
            <Link to="/" className="flex-none" aria-label="Dragonblight home">
              <DragonLogo />
            </Link>
            <div className="flex flex-none ml-3 max-[500px]:ml-1.5">
              <FlavorToggle />
            </div>
          </div>

          <NavigationMenu.Root className="desktop-nav-menu flex-1 justify-start">
            <NavigationMenu.List className="flex gap-1 list-none">
              {shownTabs.map((tab) => (
                <NavigationMenu.Item key={tab.to}>
                  <NavigationMenu.Link asChild active={isActive(tab, pathname)}>
                    <Link to={tab.to} className="nav-tab">
                      <span className="nav-label">{tab.label}</span>
                      {tab.isNew && <span className="nav-new-badge">New</span>}
                    </Link>
                  </NavigationMenu.Link>
                </NavigationMenu.Item>
              ))}
            </NavigationMenu.List>
          </NavigationMenu.Root>

          {/* signing up and in (Battle.net), the profile icon, match emails, and on retail and MoP Classic alt tracking */}
          <AccountButton />

          <a
            className="desktop-nav-menu flex-none items-center justify-center w-9 h-9 rounded-[var(--db-radius-sm)] text-[color:var(--db-text-secondary)] bg-white/[0.04] border border-[color:var(--db-border-strong)] hover:bg-white/[0.08] hover:text-white transition-colors"
            href={discordUrl}
            target="_blank"
            rel="noopener noreferrer"
            aria-label="Join our Discord"
            title="Join our Discord"
          >
            <DiscordLogoIcon width={19} height={19} aria-hidden />
          </a>

          <div className="mobile-nav ml-auto">
            <Dialog.Root>
              <Dialog.Trigger asChild>
                <button type="button" aria-label="Menu" className="flex-none flex items-center justify-center p-2 -mr-2 cursor-pointer text-white">
                  <svg
                    xmlns="http://www.w3.org/2000/svg"
                    className="h-6 w-6"
                    fill="none"
                    viewBox="0 0 24 24"
                    stroke="currentColor"
                    aria-hidden
                  >
                    <path
                      strokeLinecap="round"
                      strokeLinejoin="round"
                      strokeWidth={2}
                      d="M4 6h16M4 12h16M4 18h16"
                    />
                  </svg>
                </button>
              </Dialog.Trigger>
              <Dialog.Portal>
                <Dialog.Overlay className="bg-black/60 backdrop-blur-sm data-[state=open]:animate-overlayShow fixed inset-0" />
                <Dialog.Content aria-describedby={undefined} className="mobile-nav-dialog data-[state=open]:animate-contentShow">
                  <Dialog.Title className="sr-only">Menu</Dialog.Title>
                  <DialogCloseButton />
                  <nav aria-label="Menu">
                    <ul className="flex flex-col gap-2 list-none px-4 pt-4">
                      <MobileLink href={flavorHref("/")} active={pathname === "/"}>Home</MobileLink>
                      {isForever && <MobileLink href={flavorHref("/stats")} active={pathname.startsWith("/stats")}>Stats</MobileLink>}
                      {/* the ladder pages have no Forever data yet */}
                      {!isForever && (<>
                        <MobileLink href={flavorHref("/rankings")} active={pathname.startsWith("/rankings")}>Rankings</MobileLink>
                        <MobileLink href={flavorHref("/guild-rankings")} active={pathname.startsWith("/guild")}>Guilds</MobileLink>
                        <MobileLink href={flavorHref("/activity")} active={pathname.startsWith("/activity")}>Activity</MobileLink>
                        <MobileLink href={flavorHref("/cutoffs")} active={pathname.startsWith("/cutoffs")}>Cutoffs</MobileLink>
                        <MobileLink href={flavorHref("/class-stats")} active={pathname.startsWith("/class-stats")}>Stats</MobileLink>
                      </>)}
                      {/* Comp Score is retail only for now */}
                      {isRetail && <MobileLink href={flavorHref("/composition-score")} active={pathname.startsWith("/composition-score")}>Comp Score</MobileLink>}
                      {/* LFG is on retail and MoP Classic */}
                      {!isForever && <MobileLink href={flavorHref("/lfg")} active={pathname.startsWith("/lfg")}>LFG</MobileLink>}
                      <MobileLink href={flavorHref("/account")} active={pathname.startsWith("/account")}><AccountLabel /></MobileLink>
                      <MobileLink href={discordUrl}>Discord</MobileLink>
                    </ul>
                  </nav>
                </Dialog.Content>
              </Dialog.Portal>
            </Dialog.Root>
          </div>
        </div>
      </header>
    </Theme>
  );
}

export default NavBar;
