import { Card, Container, Flex } from "@radix-ui/themes";
import { Outlet, useLocation } from "react-router";
import SiteFooter from "../site-footer/site-footer";
import HeroBackdrop from "../home-page/hero-backdrop";
import HomeHeader from "../home-page/home-header";
import ForeverSearch from "./forever-search";

// The page frame for /forever. It matches HomePage, with ForeverSearch in place of the
// realm search: Forever characters are looked up by name and surname with no realm.
function ForeverHome() {
  // only the landing page has the header, the centered search and the wide column; every other page keeps its own width
  const { pathname } = useLocation();
  const isLanding = pathname === "/";
  // a character page has the whole artwork behind it, with no header and no search
  const isCharacter = pathname.startsWith("/character/");
  let columnClass = "w-full items-center";
  let searchClass = "mb-5 m-20 max-[800px]:mx-0 max-w-[70vw] max-[800px]:max-w-[90vw] w-full";
  let outletClass = "flex flex-row justify-center items-center z-10";
  let containerClass = "pt-[var(--db-hero-drop)]";
  if (isLanding) {
    columnClass = "w-full max-w-[var(--db-container)] mx-auto px-4 sm:px-6 pt-14 pb-10 items-center";
    searchClass = "w-full mb-10 sm:mb-14";
    outletClass = "w-full z-10";
  }
  if (/^\/(addons|account|stats|guild|support|terms|cookies|privacy)(\/|$)/.test(pathname)) {
    // the search and the page under it are one column, as wide as the landing page's
    columnClass = "w-full max-w-[var(--db-container)] mx-auto px-4 sm:px-6 pt-14 pb-10 items-center";
    searchClass = "w-full mb-8";
    outletClass = "w-full z-10";
  }
  if (isCharacter) {
    // the tabs start right under the nav bar; .hero-backdrop-full moves the artwork up to match
    containerClass = "";
  }

  return (
    <div>
      <HeroBackdrop full={isCharacter} />
      <Container minHeight="100vh" className={containerClass}>
        <Flex direction="column" gap="5" className={columnClass}>
          {isLanding && <HomeHeader />}
          {/* phones drop the side margins, or the search and its results get squeezed into a third of the screen */}
          {!isCharacter && (
            <Card className={`${searchClass} bg-black/60`}>
              <ForeverSearch placeholder="Search WoW Character (Name Surname)" />
            </Card>
          )}
          <div className={outletClass}>
            <Outlet></Outlet>
          </div>
        </Flex>
      </Container>
      <SiteFooter />
    </div>
  );
}

export default ForeverHome;
