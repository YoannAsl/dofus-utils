export function misreaderOf({ integer, pick, chance, many }) {
  const LOOKALIKES = { O: "0DQ", D: "O", I: "1l|LJT!", L: "I1", U: "V", V: "U", E: "FB", F: "E", M: "N", N: "M", B: "8E", S: "5Z", Z: "2S", G: "6C", C: "G", A: "RÀ", R: "A" };
  const SPLITS = { U: ["IJ", "II", "LI", "LJ"], M: ["RN", "rn"], D: ["CL"] };
  const LETTERS = "ABDEFIMNOPRSTUVZ";

  const edit = (name) => {
    const at = integer(0, name.length - 1);
    const letter = name[at].toUpperCase();
    const put = (text) => name.slice(0, at) + text + name.slice(at + 1);
    const kind = pick(["lookalike", "lookalike", "lookalike", "split", "drop", "add", "swap", "dash"]);
    if (kind === "lookalike") return put(LOOKALIKES[letter] ? pick([...LOOKALIKES[letter]]) : letter);
    if (kind === "split") return put(SPLITS[letter] ? pick(SPLITS[letter]) : letter);
    if (kind === "drop") return name.length > 1 ? put("") : name;
    if (kind === "add") return put(letter + pick([...LETTERS]));
    if (kind === "swap") return put(pick([...LETTERS]));
    return put(`${letter}${pick(["-", ".", "'"])}`);
  };

  const cut = (name) => name.slice(0, integer(8, 12)) + pick(["…", "...", "..", " …"]);

  const misread = (name) => {
    let read = chance(0.25) ? cut(name) : name;
    for (let count = pick([0, 1, 1, 1, 2, 2, 3, 4]); count > 0; count -= 1) read = edit(read);
    return chance(0.05) ? read.toLowerCase() : read;
  };

  const inPieces = (name) => {
    const words = [];
    for (let rest = name; rest.length; ) {
      const size = integer(2, 6);
      words.push(rest.slice(0, size));
      rest = rest.slice(size);
    }
    return words;
  };

  const capture = (names) => {
    const height = integer(9, 26);
    const lineOf = (words, x, y) => {
      let left = x;
      const placed = words.map((text) => {
        const box = { x: left, y: y + integer(-1, 1), width: text.length * height * 0.6, height: height + integer(-1, 1) };
        left += box.width + height * 0.4;
        return { text, box };
      });
      return { text: words.join(" "), words: placed };
    };
    const lines = names.flatMap((name, index) => {
      const y = 20 + index * height * 2.6;
      const read = misread(name);
      const words = chance(0.2) ? inPieces(read) : [read];
      const label = [pick(["GEN.", "GEN", "Gen.", "CEN."]), String(integer(1, 10))];
      if (chance(0.06)) return [lineOf([pick(["POPO", "??", "1", "AUV SAU"])], 10, y), lineOf(label, 400, y)];
      if (chance(0.3)) return [lineOf([...words, ...label], 10, y)];
      return [lineOf(words, 10, y), ...(chance(0.85) ? [lineOf(label, 400, y + integer(-2, 2))] : []), ...(chance(0.3) ? [lineOf(["Niv.", String(integer(1, 100))], 500, y)] : [])];
    });
    if (chance(0.5)) lines.push(lineOf([pick(["Fécondes", "Filtre", "Mes montures", "Étable"])], 10, 2));
    return lines.sort(() => (chance(0.5) ? 1 : -1));
  };

  const typed = (names) => {
    const words = names.map((name) => {
      if (chance(0.15)) return cut(name).replace(" ", "");
      if (chance(0.1)) return edit(name);
      if (chance(0.1)) return name.toLowerCase();
      if (chance(0.1)) return name.replace("SAUVSAUV", "SAUV");
      return chance(0.05) ? pick(["coucou", "12", "M"]) : name;
    });
    const kind = pick(["text", "text", "list", "object", "fence", "broken"]);
    if (kind === "text") return words.map((word) => word + pick([" ", "\n", "\r\n", ", ", ";", "\t"])).join("");
    if (kind === "list") return JSON.stringify(words);
    const report = JSON.stringify({ mounts: words, illisibles: many(integer(0, 2), () => pick(["F??", "", "ligne 4"])) }, null, 2);
    if (kind === "object") return report;
    if (kind === "fence") return ["```json", report, "```"].join("\n");
    return `${JSON.stringify(words)}\n${names.join("\n")}`;
  };

  const misreadColour = (label) => {
    let read = label;
    for (let count = pick([0, 0, 1, 1, 2, 4]); count > 0; count -= 1) {
      const at = integer(0, read.length - 1);
      read = read.slice(0, at) + pick(["", "", "i", "l", "0", "é", "o", " "]) + read.slice(at + 1);
    }
    return chance(0.1) ? read.toUpperCase() : read;
  };

  return { misread, misreadColour, capture, typed };
}
