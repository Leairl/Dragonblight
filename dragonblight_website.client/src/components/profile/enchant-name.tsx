/** An enchant's name. "Enchant Boots - " only repeats the slot, so phones leave it out (enchant-slot). */
function EnchantName({ name }: { name: string }) {
  const parts = /^(Enchant [^-]+ - )(.+)$/.exec(name);
  if (!parts) {
    return name;
  }
  return <><span className="enchant-slot">{parts[1]}</span>{parts[2]}</>;
}

export default EnchantName;
