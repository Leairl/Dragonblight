import { Card, Container, Flex } from "@radix-ui/themes";
import { Outlet, useLocation } from "react-router";
import SiteFooter from "../site-footer/site-footer";
import HeroBackdrop from "./hero-backdrop";
import HomeHeader from "./home-header";
import CharacterSearch from "../character-search/character-search";


function HomePage() {
  // only the landing page has the header, the centered search and the wide column; every other page keeps its own width
  const { pathname } = useLocation();
  const isLanding = pathname === "/";
  // a character page has the same header, smaller, over the whole artwork
  const isCharacter = pathname.startsWith("/profile/");
  let columnClass = "w-full items-center";
  let searchClass = "mb-5 m-20 max-[800px]:mx-0 max-w-[70vw] max-[800px]:max-w-[90vw] w-full";
  let outletClass = "flex flex-row justify-center items-center z-10";
  if (isLanding) {
    columnClass = "w-full max-w-[var(--db-container)] mx-auto px-4 sm:px-6 pt-14 pb-10 items-center";
    searchClass = "w-full max-w-[640px] mb-16 sm:mb-24";
    outletClass = "w-full z-10";
  }
  if (isCharacter) {
    columnClass = "w-full items-center pt-8";
    // as wide as the profile under it: the gear column and the stat cards beside it
    searchClass = "w-full max-w-[calc(60vw+12.5rem)] max-[801px]:max-w-[95vw] mb-5 profile-search";
  }

  return (
    <div>
      <HeroBackdrop full={isCharacter} />
      <Container minHeight="100vh" className="pt-[var(--db-hero-drop)]">
        <Flex direction="column" gap="5" className={columnClass}>
          {(isLanding || isCharacter) && <HomeHeader small={isCharacter} />}
          {/* phones drop the side margins, or the search and its results get squeezed into a third of the screen */}
          <Card className={`${searchClass} bg-black/60`}>
            <CharacterSearch placeholder="Search WoW Character" />
          </Card>
          <div className={outletClass}>
        <Outlet></Outlet>
      </div>
        </Flex>
      </Container>
      <SiteFooter />
    </div>
  );

}

export default HomePage;
