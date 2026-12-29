//A real minus sign, so losses line up with the gains above them
export function formatPoints(points: number): string {
  if (points > 0) {
    return `+${points}`;
  }
  if (points < 0) {
    return `\u2212${Math.abs(points)}`;
  }
  return `${points}`;
}
