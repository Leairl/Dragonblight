import { useLayoutEffect, useRef } from "react";
import { useLocation, useNavigationType } from "react-router";

//Opens every new page at the top; the router keeps the scroll position otherwise. It runs after the page
//changes, so Back still returns to where the player was. Tabs and filters replace the URL and stay put.
function ScrollToTop() {
  const location = useLocation();
  const type = useNavigationType();
  const previous = useRef(location);

  useLayoutEffect(() => {
    const before = previous.current;
    if (before === location) {
      return;
    }
    previous.current = location;
    const samePath = before.pathname === location.pathname;
    const newPage = type === "PUSH" && !samePath;
    //a link to the page you're already on, such as the logo on the home page
    const sameLink = type === "REPLACE" && samePath && before.search === location.search;
    if (newPage || sameLink) {
      window.scrollTo(0, 0);
    }
  }, [location, type]);

  return null;
}

export default ScrollToTop;
