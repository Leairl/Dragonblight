declare const $WowheadPower: { refreshLinks: () => void } | undefined;

//Has Wowhead's script add its tooltips and icons to the links on the page. Does nothing when the script
//didn't load, as with an ad blocker
export function refreshWowheadLinks() {
  if (typeof $WowheadPower !== "undefined") {
    $WowheadPower.refreshLinks();
  }
}
