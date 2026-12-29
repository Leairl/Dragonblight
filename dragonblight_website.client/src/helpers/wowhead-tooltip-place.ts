//Wowhead hangs the achievement's icon on the tooltip's top left corner, so there is room for it next to the link
const gap = 6;
const iconSize = 40;
//the nav bar covers the top of the page
const topEdge = 64;
const edge = 8;

let stopPlacing: (() => void) | undefined = undefined;

//Moves Wowhead's tooltip beside the link, with the link at the middle of its left side.
//Wowhead puts it above the link's right corner, and does so again at every move of the mouse, so its changes are followed.
export function placeTooltipBeside(link: HTMLElement) {
  stopPlacing?.();

  function place() {
    if (!link.isConnected) {
      stopPlacing?.();
      return;
    }
    const tooltip = document.querySelector<HTMLElement>('body > .wowhead-tooltip[data-visible="yes"], body > div > .wowhead-tooltip[data-visible="yes"]');
    if (!tooltip || tooltip.offsetHeight === 0) {
      return;
    }
    const rect = link.getBoundingClientRect();
    const middle = rect.top + rect.height / 2;
    //the box drawn inside can be wider than the tooltip's own element
    const width = Math.max(tooltip.offsetWidth, tooltip.scrollWidth, tooltip.querySelector("table")?.offsetWidth ?? 0);
    const beside = rect.right + gap * 2 + iconSize;
    //the body has the scrollbar
    const left = Math.min(beside, document.body.clientWidth - width - edge);
    const lowest = window.innerHeight - tooltip.offsetHeight - edge;
    let top = Math.max(topEdge, Math.min(middle - tooltip.offsetHeight / 2, lowest));
    //it may cover the end of the link to fit. With less room than that it goes over the link, or under it
    if (beside - left > rect.width / 2) {
      top = rect.top - tooltip.offsetHeight - gap;
      if (top < topEdge) {
        top = rect.bottom + gap;
      }
    }
    setPixels(tooltip, "left", left + window.scrollX);
    setPixels(tooltip, "top", top + window.scrollY);
  }

  const observer = new MutationObserver(place);
  observer.observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ["style", "data-visible"] });
  stopPlacing = () => {
    observer.disconnect();
    stopPlacing = undefined;
  };
  place();
}

export function stopPlacingTooltip() {
  stopPlacing?.();
}

//only when it changes, since the observer sees these too
function setPixels(element: HTMLElement, side: "left" | "top", value: number) {
  const current = parseFloat(element.style[side]);
  if (Number.isNaN(current) || Math.abs(current - value) > 0.5) {
    element.style[side] = `${value}px`;
  }
}
