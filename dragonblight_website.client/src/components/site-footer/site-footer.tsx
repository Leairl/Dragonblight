import { Link } from "react-router";

//--db-accent is under 4.5:1 on the page background, so Support Me uses the lighter red
const footerLinks = [
  { to: "/terms", label: "Terms of Use", color: "text-[var(--db-text-secondary)]" },
  { to: "/cookies", label: "Cookie Policy", color: "text-[var(--db-text-secondary)]" },
  { to: "/privacy", label: "Privacy Policy", color: "text-[var(--db-text-secondary)]" },
  { to: "/support", label: "Support Me", color: "text-[var(--db-accent-hover)]" },
];

function SiteFooter() {
  return (
    <footer className="relative z-10 mt-10 border-t border-[var(--db-border)] px-4 sm:px-6 py-6">
      <div className="mx-auto w-full max-w-[calc(var(--db-container)-48px)]">
        <div className="flex flex-col items-center gap-5 sm:flex-row sm:justify-between">
          <Link to="/" className="flex shrink-0 items-center gap-2.5">
            <img className="block h-11 w-11" src="/Nav/dragon.png" width={192} height={192} alt="" />
            <img className="block h-7 w-auto" src="/Nav/db_io.webp" width={552} height={98} alt="Dragonblight" />
          </Link>
          <nav aria-label="Footer" className="grid grid-cols-2 justify-items-center gap-x-8 gap-y-2 text-xs sm:flex sm:gap-x-5">
            {footerLinks.map((link) => (
              <Link
                key={link.to}
                to={link.to}
                className={`${link.color} hover:text-white`}
              >
                {link.label}
              </Link>
            ))}
          </nav>
        </div>
        <div className="mt-5 text-center text-xs text-[var(--db-text-muted)] sm:text-left">
          <p>© 2024-{new Date().getFullYear()} Dragonblight. All rights reserved.</p>
          <p className="mt-1 text-balance sm:text-wrap">
            World of Warcraft and Blizzard Entertainment are trademarks of Blizzard Entertainment, Inc. Dragonblight is
            not affiliated with or endorsed by Blizzard.
          </p>
        </div>
      </div>
    </footer>
  );
}

export default SiteFooter;
