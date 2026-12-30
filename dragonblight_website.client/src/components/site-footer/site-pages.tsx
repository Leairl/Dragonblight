import { ReactNode } from "react";
import { Link, NavLink } from "react-router";
import { discordUrl } from "../../helpers/site-links";
import "./site-pages.css";

const lastUpdated = "December 30, 2026";

const pages = [
  { to: "/terms", label: "Terms of Use" },
  { to: "/cookies", label: "Cookie Policy" },
  { to: "/privacy", label: "Privacy Policy" },
];

interface SiteSection {
  id: string; // its address on the page
  title: string;
  body: ReactNode;
}

function SitePage({ title, intro, sections }: { title: string; intro: string; sections: SiteSection[] }) {
  return (
    <div className="legal-page">
      <h1>{title}</h1>
      <p className="legal-updated">Last updated {lastUpdated}</p>
      <p className="legal-intro">{intro}</p>
      <nav className="legal-pages" aria-label="Policies">
        {pages.map((page) => <NavLink key={page.to} to={page.to}>{page.label}</NavLink>)}
      </nav>
      <div className="legal-columns">
        <nav className="legal-contents" aria-label="On this page">
          {sections.map((section) => <a key={section.id} href={`#${section.id}`}>{section.title}</a>)}
        </nav>
        <div className="legal-card">
          {sections.map((section) => (
            <section key={section.id} id={section.id} className="legal-section">
              <h2>{section.title}</h2>
              {section.body}
            </section>
          ))}
        </div>
      </div>
    </div>
  );
}

function OutLink({ to, children }: { to: string; children: ReactNode }) {
  return <a href={to} target="_blank" rel="noopener noreferrer">{children}</a>;
}

function DiscordLink() {
  return <OutLink to={discordUrl}>Dragonblight Discord</OutLink>;
}

function AdChoices() {
  return <>
    You can turn off ads based on your interests
    at <OutLink to="https://optout.aboutads.info/">AboutAds</OutLink> in the US
    or <OutLink to="https://www.youronlinechoices.eu/">Your Online Choices</OutLink> in Europe. You will still see ads, just less personal ones.
  </>;
}

const termsSections: SiteSection[] = [
  {
    id: "about",
    title: "What Dragonblight is",
    body: <>
      <p>
        Dragonblight is a fan-made website about World of Warcraft, mostly its player-versus-player (PvP) side. It covers
        three versions of the game: Retail, Mists of Pandaria Classic and WoW Forever. The site is free to use, and ads and supporters help pay for it. You only need to sign in for
        Looking for Group and account settings.
      </p>
      <p>Dragonblight is not made, run, sponsored or endorsed by Blizzard Entertainment.</p>
    </>,
  },
  {
    id: "features",
    title: "What you'll find here",
    body: <>
      <p>What is available depends on the version of the game you picked.</p>
      <ul>
        <li><strong>Characters and guilds.</strong> Gear, talents, stats, ratings, earlier names, other characters of the same player, guild pages, and side-by-side comparisons.</li>
        <li><strong>Ladders.</strong> Rankings, recent activity, title cutoffs, class and composition statistics, and Comp Score.</li>
        <li><strong>Looking for Group.</strong> Posts, a queue and group chat for players who want to play together.</li>
        <li><strong>News.</strong> Blizzard's forum posts, Wowhead's news, live Twitch streams and a list of PvP addons.</li>
      </ul>
    </>,
  },
  {
    id: "accuracy",
    title: "How accurate it is",
    body: <>
      <p>
        Character and ladder data comes from Blizzard Entertainment's official data service. It can be hours behind the
        game. All of it is provided as is, with no guarantee that it is accurate, complete or available.
      </p>
      <p>Blizzard doesn't publish everything, so these are Dragonblight's own estimates and can be wrong:</p>
      <ul>
        <li>Estimated title cutoffs</li>
        <li>Which characters belong to the same player</li>
        <li>Who queued together, and the activity and win rates based on it</li>
        <li>PvP item levels and stats, Comp Score and damage simulations</li>
      </ul>
      <p>If something looks wrong, tell us on the <DiscordLink />.</p>
    </>,
  },
  {
    id: "accounts",
    title: "Signing in",
    body: <>
      <p>
        You sign in through Battle.net. We never see your password. Only sign in with an account that is yours, and use
        Sign out everywhere on the <Link to="/account">Account page</Link> if you think someone else got in.
      </p>
      <p>Dragonblight isn't meant for children under 13.</p>
    </>,
  },
  {
    id: "lfg",
    title: "Looking for Group",
    body: <>
      <p>
        You are responsible for what you write in posts and group chats, and for the invites you share. Don't harass
        people, pretend to be someone else, advertise or sell boosts, share anyone's private information, or post anything
        illegal. Don't use the site to collect players' details.
      </p>
      <p>
        We can remove posts and messages, or close access for someone who breaks these rules. Report a problem on
        the <DiscordLink />. Players you meet here are strangers: Dragonblight doesn't check who they are.
      </p>
    </>,
  },
  {
    id: "supporters",
    title: "Supporters",
    body: <>
      <p>
        You can support the site on Patreon, from $5 a month. It is optional. Patreon takes the payment under its own
        terms, and you change or cancel your pledge there. Ask about refunds there too.
      </p>
      <p>
        Supporters who connect Patreon on the Account page get a badge on their characters, their Twitch channel on the
        home page while they are live, and a 30-day activity view. These extras can change, and they end when the pledge
        does.
      </p>
    </>,
  },
  {
    id: "fair-use",
    title: "Using the site fairly",
    body: <p>
      Don't try to break, overload or get around the limits of the site, and don't copy its data in bulk with automated
      tools.
    </p>,
  },
  {
    id: "trademarks",
    title: "Names, images and trademarks",
    body: <>
      <p>
        World of Warcraft®, Warcraft® and Blizzard Entertainment® are trademarks or registered trademarks of Blizzard
        Entertainment, Inc., in the U.S. and/or other countries. The game's names, artwork, icons and data belong to
        Blizzard.
      </p>
      <p>Tooltips and news from Wowhead belong to Wowhead and Blizzard. Dragonblight's own design, code and logo belong to Dragonblight.</p>
    </>,
  },
  {
    id: "other-sites",
    title: "Other websites",
    body: <p>
      The site shows content from, or links to, Blizzard, Wowhead, Twitch, Patreon, Discord and CurseForge. Their own terms
      and privacy policies apply when you use them. Dragonblight isn't responsible for what they do.
    </p>,
  },
  {
    id: "changes",
    title: "Changes",
    body: <p>
      Features can be added, changed or removed, and the site can be offline at times. These terms can change too. The date
      at the top shows the latest version, and by using the site you agree to it.
    </p>,
  },
];

export function TermsPage() {
  return (
    <SitePage
      title="Terms of Use"
      intro="What Dragonblight is, how far you can trust its information, and the rules for using it. By using the site, you agree to these terms."
      sections={termsSections}
    />
  );
}

interface SavedItem {
  name: string;
  purpose: string;
  lasts: string;
}

const cookies: SavedItem[] = [
  { name: "__Host-dragonblight_lfg", purpose: "Keeps you signed in. It is encrypted, and only set if you sign in with Battle.net.", lasts: "Until you sign out, or up to 30 days after your last visit" },
  { name: "lfg_state", purpose: "Makes sure a Battle.net sign-in was started by you.", lasts: "10 minutes, or until you are back on the site" },
  { name: "supporter_state", purpose: "The same, while you connect Patreon.", lasts: "10 minutes, or until you are back on the site" },
  { name: "supporter_twitch_state", purpose: "The same, while you connect Twitch.", lasts: "10 minutes, or until you are back on the site" },
  { name: "dragonblight_visitor", purpose: "A random code, set when you open a profile, so the same visit isn't counted twice in its views.", lasts: "24 hours" },
  { name: "showModelViewer", purpose: "Remembers whether you turned the 3D character model on.", lasts: "Until you close your browser" },
];

const storage: SavedItem[] = [
  { name: "itemLevelMode", purpose: "Remembers whether you want to see PvP or PvE item levels.", lasts: "Until you clear it" },
  { name: "pvpFloorsByBonus.v1", purpose: "Item levels already looked up, so profiles load faster. Game data only.", lasts: "Until you clear it" },
  { name: "foreverRefreshed", purpose: "The WoW Forever characters you just refreshed, so you see their new data.", lasts: "Used for 5 minutes, gone when you close the tab" },
];

function SavedTable({ items }: { items: SavedItem[] }) {
  return (
    <table className="legal-table">
      <thead>
        <tr><th scope="col">Name</th><th scope="col">What it does</th><th scope="col">How long it lasts</th></tr>
      </thead>
      <tbody>
        {items.map((item) => (
          <tr key={item.name}>
            <th scope="row">{item.name}</th>
            <td>{item.purpose}</td>
            <td>{item.lasts}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

const cookieSections: SiteSection[] = [
  {
    id: "summary",
    title: "The short version",
    body: <ul>
      <li>Dragonblight's own cookies keep you signed in, count profile views and remember a setting.</li>
      <li>Ads help pay for the site. The companies that supply them can use their own cookies.</li>
      <li>The Twitch player on the home page comes from Twitch, which can save its own cookies.</li>
    </ul>,
  },
  {
    id: "cookies",
    title: "Cookies we set",
    body: <SavedTable items={cookies} />,
  },
  {
    id: "storage",
    title: "Saved in your browser only",
    body: <SavedTable items={storage} />,
  },
  {
    id: "ads",
    title: "Advertising cookies",
    body: <>
      <p>
        Advertising companies can use cookies and similar codes to choose ads, limit how often you see the same one, and
        count views and clicks. They can base ads on your visits to this and other websites.
      </p>
      <p>
        Where the law requires your permission for these cookies, you are asked first. <AdChoices />
      </p>
    </>,
  },
  {
    id: "others",
    title: "Other companies",
    body: <>
      <p>Your browser loads some parts of the site from other companies. They can save their own cookies, under their own rules:</p>
      <ul>
        <li>
          <strong>Twitch</strong> runs the stream on the home page, which starts by itself when someone is live. It can save
          cookies for the player and for its own ads. See <OutLink to="https://www.twitch.tv/p/legal/cookie-notice/">Twitch's cookie notice</OutLink>.
        </li>
        <li>
          <strong>Cloudflare</strong> protects the site and may set security cookies, such as <strong>__cf_bm</strong> or <strong>cf_clearance</strong>.
          See <OutLink to="https://developers.cloudflare.com/fundamentals/reference/policies-compliances/cloudflare-cookies/">Cloudflare's list</OutLink>.
        </li>
        <li><strong>Wowhead</strong> supplies tooltips and icons.</li>
        <li><strong>Google Fonts</strong> and <strong>jQuery</strong> supply the lettering and a script.</li>
        <li><strong>Blizzard</strong> supplies character pictures and pictures in forum posts.</li>
      </ul>
    </>,
  },
  {
    id: "control",
    title: "Deleting or blocking them",
    body: <>
      <p>
        You can see and delete all of this in your browser's settings, usually under Privacy, then Cookies or Site data. A
        private window forgets everything when you close it.
      </p>
      <p>
        Rankings and profiles work without cookies. You will be signed out, settings go back to normal, and signing in or
        connecting Patreon or Twitch won't work while cookies are blocked.
      </p>
    </>,
  },
  {
    id: "changes",
    title: "Changes",
    body: <p>If the site starts saving something new, this page will be updated. The <Link to="/privacy">Privacy Policy</Link> covers everything else we handle.</p>,
  },
];

export function CookiePage() {
  return (
    <SitePage
      title="Cookie Policy"
      intro="What Dragonblight saves in your browser, why, and how to remove it."
      sections={cookieSections}
    />
  );
}

const privacySections: SiteSection[] = [
  {
    id: "summary",
    title: "The short version",
    body: <ul>
      <li>You can look around without an account.</li>
      <li>Most of what we store is World of Warcraft character data from Blizzard.</li>
      <li>If you sign in, we store your BattleTag, your characters and what you write in Looking for Group.</li>
      <li>Ads help pay for the site. We don't give advertisers your account, your BattleTag or your messages.</li>
    </ul>,
  },
  {
    id: "characters",
    title: "Character data",
    body: <>
      <p>
        We get character, guild and ladder data from Blizzard Entertainment's official data service, whether or not the
        player uses Dragonblight. It is provided as is, with no guarantee that it is accurate. It covers names, realms, race, class, level,
        guild, gear, talents, achievements, ratings and wins and losses.
      </p>
      <p>From it, the site also keeps or works out:</p>
      <ul>
        <li><strong>Rating history</strong>, for the graphs and activity pages.</li>
        <li><strong>Earlier names and realms.</strong> A profile shows them, and the old name leads to the new one.</li>
        <li>
          <strong>Characters of the same player.</strong> A guess, from account-wide achievements earned at the same moment
          or, in WoW Forever, from shared pets.
        </li>
        <li><strong>Who played together.</strong> A guess, from matching wins and losses.</li>
        <li><strong>Profile views.</strong> A total for each character.</li>
      </ul>
    </>,
  },
  {
    id: "hidden",
    title: "Hidden characters",
    body: <>
      <p>
        If you hide a character in Blizzard's settings, we no longer get its profile. If it is still on a ladder, its page
        here says the profile is hidden and shows only what we know from the ladder and earlier data, such as name, realm, level, class,
        race, faction and when it was last seen, with a dark outline of the character.
      </p>
      <p>
        To stop a character being listed as someone's alt, sign in and turn it off under Alt tracking on
        the <Link to="/account">Account page</Link>. That also takes a supporter badge off it. It doesn't remove its profile,
        ladder entry, rating history or earlier names.
      </p>
    </>,
  },
  {
    id: "account",
    title: "If you sign in with Battle.net",
    body: <>
      <p>Battle.net tells us who you are. It never gives us your password or email address, and we don't keep its access key. We store:</p>
      <ul>
        <li>Your Battle.net account number and BattleTag</li>
        <li>Your account's characters of level 10 and up, with their realm, class, level and ratings</li>
        <li>When you first and last signed in and were last active, and the profile icon you pick</li>
        <li>An email address, only if you give one for match notifications</li>
      </ul>
    </>,
  },
  {
    id: "lfg",
    title: "Looking for Group",
    body: <ul>
      <li><strong>Everyone can see</strong> your open posts: character, spec, ratings, note, voice choice, schedule and roughly when you were last active.</li>
      <li><strong>Anyone signed in can see</strong> the BattleTag on your posts, so players can add you.</li>
      <li><strong>Your group can see</strong> your BattleTag, chat messages and any Discord invite you share, once everyone has accepted.</li>
    </ul>,
  },
  {
    id: "supporters",
    title: "Patreon and Twitch",
    body: <>
      <p>
        If you connect Patreon, we store your Patreon account number, whether your pledge is active, when the next payment is
        due, and an encrypted key to check it again. We never see your card details.
      </p>
      <p>
        If you connect Twitch, or Patreon shares your Twitch account, we store your channel's name and number. We keep no
        access to your Twitch account.
      </p>
      <p>Your badge, and your stream while you are live, are public.</p>
    </>,
  },
  {
    id: "visits",
    title: "When you visit",
    body: <ul>
      <li>
        <strong>Your connection.</strong> The server and Cloudflare, which stands in front of it, receive your IP address and
        browser details. We use the address to limit how many requests one visitor can make and to keep the site safe. Server logs can contain
        technical details of requests that fail.
      </li>
      <li>
        <strong>Profile views.</strong> To count a visitor once a day, we keep a scrambled code made from your IP address and one
        made from a random cookie for 24 hours. The address itself isn't kept with it.
      </li>
      <li><strong>Statistics.</strong> Cloudflare may count visits and measure how fast pages load.</li>
      <li><strong>Searches.</strong> What you type goes to our server to find matches. We don't keep a history of your searches.</li>
      <li><strong>Do Not Track.</strong> We don't follow you across other websites ourselves, so the site works the same with that setting on. Advertising companies may.</li>
    </ul>,
  },
  {
    id: "ads",
    title: "Advertising",
    body: <>
      <p>
        Ads on the site come from advertising companies. When an ad loads, they can receive your IP address, browser and
        device details, roughly where you are and the page you are on. They can use cookies to show ads based on your visits to this and other
        websites, and to count views and clicks.
      </p>
      <p>
        We don't give them your account details, BattleTag, email address, messages or the character data we get from Blizzard. Their own privacy
        policies cover what they do with what they collect.
      </p>
      <p>Where the law requires your permission for this, you are asked first. <AdChoices /></p>
    </>,
  },
  {
    id: "companies",
    title: "Other companies",
    body: <>
      <p>These receive your IP address and browser details when your browser loads something from them:</p>
      <ul>
        <li><strong>Wowhead</strong>, for tooltips, icons, item levels and news pictures. 3D models come through our own server.</li>
        <li><strong>Twitch</strong>, for the stream on the home page.</li>
        <li><strong>Blizzard</strong>, for character pictures and pictures in forum posts. A forum post can also contain pictures from other sites.</li>
        <li><strong>Google Fonts</strong> and <strong>jQuery</strong>, for the lettering and a script.</li>
      </ul>
      <p>
        Our hosting company and Cloudflare handle data for us so the site can run, and an email service sends any emails you
        asked for. Battle.net, Patreon and Twitch learn that you connected your account when you do. These companies can be in the United
        States or elsewhere outside your country.
      </p>
    </>,
  },
  {
    id: "retention",
    title: "How long we keep it",
    body: <ul>
      <li><strong>Copies of profiles:</strong> usually 2 hours to a day, then fetched from Blizzard again.</li>
      <li><strong>Rating history, earlier names, view totals and the list of known characters:</strong> no fixed limit.</li>
      <li><strong>Same-player guesses:</strong> 30 days in WoW Forever, no fixed limit in Retail and MoP Classic.</li>
      <li><strong>Your account, posts, groups and chat messages:</strong> no fixed limit. Closing a post takes it off the board but doesn't delete it.</li>
      <li><strong>Patreon, Twitch and email details:</strong> until you remove them.</li>
      <li><strong>Backups:</strong> something you had deleted can stay in backup copies until those are replaced.</li>
    </ul>,
  },
  {
    id: "controls",
    title: "What you can do yourself",
    body: <>
      <p>On the <Link to="/account">Account page</Link>:</p>
      <ul>
        <li><strong>Sign out</strong> ends it in this browser. <strong>Sign out everywhere</strong> ends it in all of them. Neither deletes anything.</li>
        <li><strong>Disconnect</strong> removes your Patreon details, and the Twitch channel that came with them. It doesn't cancel your pledge: do that on Patreon.</li>
        <li><strong>Remove</strong> takes off your Twitch channel.</li>
        <li><strong>Turn off</strong> deletes your email address, if you gave one.</li>
        <li><strong>Alt tracking</strong> hides characters from alt lists.</li>
      </ul>
    </>,
  },
  {
    id: "deletion",
    title: "Having your data deleted",
    body: <>
      <p>
        Ask us on the <DiscordLink /> to delete your account or a character's data, and we delete it. We may ask you to show
        that it is yours. Don't post private details in a public channel.
      </p>
      <p>
        Blizzard stays the source: a character that is still public there can come back when its ladder or profile is read
        again. Tell us if you don't want that.
      </p>
    </>,
  },
  {
    id: "rights",
    title: "Your rights",
    body: <>
      <p>
        Depending on where you live, such as in the EU or UK, you can ask to see your data, get a copy, or have it corrected,
        deleted or restricted. You can object to how it is used, take back a permission you gave, and complain to your local data
        protection authority.
      </p>
      <p>Where the law asks for a reason to use data, ours are:</p>
      <ul>
        <li><strong>To give you what you asked for:</strong> your account, Looking for Group and supporter extras.</li>
        <li><strong>Your permission:</strong> connecting Patreon or Twitch, match emails, and ads based on your interests.</li>
        <li><strong>Our legitimate interest:</strong> running a World of Warcraft site with public game data, counting views, showing ads, and keeping the site safe.</li>
      </ul>
      <p>Signing in is optional. No decisions with legal effects are made about you automatically.</p>
    </>,
  },
  {
    id: "children",
    title: "Children",
    body: <p>Dragonblight isn't meant for children under 13. If a child gave us their data, tell us and we delete it.</p>,
  },
  {
    id: "changes",
    title: "Changes and contact",
    body: <p>
      If we handle data in a new way, this page will be updated, and the date at the top changes. For questions, reach us on
      the <DiscordLink />. The <Link to="/cookies">Cookie Policy</Link> lists what is saved in your browser.
    </p>,
  },
];

export function PrivacyPage() {
  return (
    <SitePage
      title="Privacy Policy"
      intro="What information Dragonblight handles, where it comes from, who can see it and how to have it removed."
      sections={privacySections}
    />
  );
}
