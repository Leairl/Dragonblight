//the axis ticks shared by the cutoff graph and the rating history graph

export function dayLabel(time: number): string {
  return new Date(time).toLocaleDateString(undefined, { month: "short", day: "numeric" });
}

//round numbers for the rating axis, with a little room above and below the line
export function ratingTicks(ratings: number[], widestStep: number = 200): number[] {
  const lowest = Math.min(...ratings);
  const highest = Math.max(...ratings);
  const steps = [5, 10, 20, 25, 50, 100, 200, 500].filter((size) => size <= widestStep);
  const step = steps.find((size) => (highest - lowest) / size <= 4) ?? widestStep;
  const ticks = [];
  for (let tick = Math.floor((lowest - 3) / step) * step; tick < highest + 3 + step; tick += step) {
    ticks.push(tick);
  }
  return ticks;
}

//evenly spaced dates from the first point to the newest
export function timeTicks(points: { time: number }[], count: number = 7): number[] {
  if (points.length < 2) {
    return points.map((p) => p.time);
  }
  const first = points[0].time;
  const span = points[points.length - 1].time - first;
  return Array.from({ length: count }, (_, tick) => first + (span * tick) / (count - 1));
}
