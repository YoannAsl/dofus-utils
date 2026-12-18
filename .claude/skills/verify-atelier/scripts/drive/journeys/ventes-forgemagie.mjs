const ITEM = "Anneau de Padgref";
const TRADES_KEY = "dofus-trade-log-v1";
const SESSIONS_KEY = "dofus-fm-sessions-v1";

const reading = (vitality, critical) => ({
  item: ITEM.toUpperCase(),
  reliquat: 3.2,
  rows: [
    { min: 71, max: 100, value: 43, percent: false, label: "Vitalité", text: "43 Vitalité", stock: vitality },
    { min: 4, max: 6, value: 5, percent: true, label: "Critique", text: "5% Critique", stock: critical },
  ],
});

export default async function ({ page, base, step, shot, aria, storage, save, check }) {
  const readings = [];
  let sequence = 0;
  let latestRequest = 0;
  await page.route(/\/api\/smithmagic/, async (route) => {
    const request = ++latestRequest;
    const abandoned = () => page.isClosed() || request !== latestRequest;
    while (!readings.length && !abandoned()) await new Promise((resolve) => setTimeout(resolve, 50));
    if (abandoned()) return;
    await route.fulfill({ json: { cursor: `test:${++sequence}`, status: "watching", reading: readings.shift() } }).catch(() => {});
  });

  step("Open Suivi des objets and record a craft at 100 000 k");
  await page.goto(`${base}/ventes`);
  await page.getByLabel("Objet", { exact: true }).fill(ITEM);
  const option = page.getByRole("button", { name: new RegExp(`^${ITEM} Niv\\.`) }).first();
  await option.waitFor({ timeout: 20_000 });
  await option.click();
  await page.getByLabel("Coût total (k)").fill("100000");
  await page.getByRole("button", { name: "Enregistrer le craft" }).click();

  step("Start recording, then use 1 Vi, 3 Ra Vi and 2 Cri over four readings");
  await page.getByRole("button", { name: "Lancer le suivi" }).click();
  readings.push(reading([100, 50, 20], [133, 0, 0]), reading([99, 50, 20], [133, 0, 0]), reading([99, 50, 18], [132, 0, 0]), reading([99, null, 17], [131, 0, 0]));
  const session = page.getByRole("region", { name: `Forgemagie · ${ITEM}` });
  await session.waitFor();
  await page.waitForFunction(() => document.querySelector('input[aria-label="Quantité · Rune Ra Vi"]')?.value === "3" && document.querySelector('input[aria-label="Quantité · Rune Cri"]')?.value === "2");
  check((await session.getByLabel("Quantité · Rune Vi", { exact: true }).inputValue()) === "1", "1 Rune Vi, 3 Ra Vi and 2 Cri counted from the stocks");
  check(await session.getByText(ITEM, { exact: true }).isVisible(), "the session is linked to the crafted item without picking it");
  const saveButton = session.getByRole("button", { name: "Enregistrer la forgemagie" });
  check(await saveButton.isDisabled(), "saving waits for the rune prices");
  await shot("recording-without-prices");

  step("Price the runes, add a Ga Pa by hand and stop recording");
  for (const [rune, price] of [["Rune Vi", "10"], ["Rune Ra Vi", "1000"], ["Rune Cri", "5000"]]) {
    const input = session.getByLabel(`Prix unitaire · ${rune}`, { exact: true });
    await input.fill(price);
    await input.press("Tab");
  }
  await session.getByLabel("Rune à ajouter").fill("Ga Pa");
  await session.getByRole("button", { name: "Ajouter" }).click();
  const gaPa = session.getByLabel("Prix unitaire · Rune Ga Pa", { exact: true });
  await gaPa.fill("20000");
  await gaPa.press("Tab");
  await page.getByRole("button", { name: "Arrêter" }).click();
  await shot("priced");

  step("Reload before saving: the session is still there");
  await page.reload();
  await saveButton.waitFor();
  check((await storage(SESSIONS_KEY))?.[0]?.runes.length === 4, `${SESSIONS_KEY} keeps the four runes`);

  step("Save the forgemagie");
  await saveButton.click();
  const ledger = page.getByRole("table", { name: "Bilan par objet" });
  const text = async () => (await ledger.locator("tbody tr").first().innerText()).replace(/[\u202f\u00a0]/g, " ");
  await page.waitForFunction(() => /33.010/.test(document.querySelector('table[aria-label="Bilan par objet"]')?.innerText ?? ""));
  check(/133 010 k\s+Craft 100 000 k\s+FM 33 010 k/.test(await text()), "the item shows 133 010 k spent: craft 100 000 k and FM 33 010 k");
  await aria("ledger", ledger);

  step("Reload: the saved forgemagie is still there");
  const trades = await storage(TRADES_KEY);
  await save("trades.json", trades);
  check(trades.find((entry) => entry.kind === "smithmagic")?.amount === 33010, `${TRADES_KEY} holds the forgemagie at 33 010 k`);
  check(!(await storage(SESSIONS_KEY)).length, "no session is left to save");
  await page.reload();
  await ledger.waitFor();
  check(/33 010 k/.test(await text()), "the cost survives a reload");

  step("Edit the saved forgemagie: 3 Ra Vi becomes 4");
  await page.getByRole("table", { name: "Historique des crafts, forgemagies, brisages et ventes" }).getByRole("row", { name: /FM/ }).getByRole("button", { name: /^Modifier/ }).click();
  await session.getByLabel("Quantité · Rune Ra Vi", { exact: true }).fill("4");
  await saveButton.click();
  await page.waitForFunction(() => /34.010/.test(document.querySelector('table[aria-label="Bilan par objet"]')?.innerText ?? ""));
  check((await storage(TRADES_KEY)).filter((entry) => entry.kind === "smithmagic").length === 1, "the edit replaces the entry");

  step("Sell the item for 200 000 k");
  await page.getByRole("button", { name: `Noter une vente de ${ITEM}` }).click();
  await page.getByLabel("Prix de vente total (k)").fill("200000");
  await page.getByRole("button", { name: "Enregistrer la vente" }).click();
  await page.waitForFunction(() => /\+65.990/.test(document.querySelector('table[aria-label="Bilan par objet"]')?.innerText ?? ""));
  check(true, "the margin is 65 990 k, net of the craft and the forgemagie");
  await shot("sold");

  step("Record an item whose name has scrolled out of the history: its ranges identify it");
  const unnamed = (vitality) => ({
    item: "",
    reliquat: 2.4,
    rows: [
      ["Vitalité", 251, 300, false, [11042, 365, vitality]],
      ["Intelligence", 61, 80, false, [3790, 1114, 44]],
      ["Agilité", 16, 25, false, [2909, 525, 162]],
      ["Sagesse", 31, 40, false, [1189, 178, 0]],
      ["Prospection", 16, 20, false, [1126, 73, 0]],
      ["Résistances Critiques", 11, 15, false, [1408, 0, 0]],
    ].map(([label, min, max, percent, stock]) => ({ label, min, max, percent, stock, value: min, text: label })),
  });
  await page.getByRole("button", { name: "Lancer le suivi" }).click();
  readings.push(unnamed(197), unnamed(195));
  const found = page.getByRole("region", { name: "Forgemagie · Amulette Séculaire" });
  await found.waitFor({ timeout: 20_000 });
  check((await found.getByLabel("Quantité · Rune Ra Vi").inputValue()) === "2", "2 Ra Vi counted on Amulette Séculaire, found on DofusDB by its ranges");
  await shot("found-by-ranges");
  await page.getByRole("button", { name: "Arrêter" }).click();

  step("Choose the item before recording: the runes go to it whatever the forge shows");
  await page.getByLabel("Objet à forgemager").fill("Gelano");
  const gelano = page.getByRole("button", { name: /^Gelano Niv\./ }).first();
  await gelano.waitFor({ timeout: 20_000 });
  await gelano.click();
  await page.getByRole("button", { name: "Lancer le suivi" }).click();
  readings.push(unnamed(195), unnamed(194));
  const chosen = page.getByRole("region", { name: "Forgemagie · Gelano" });
  await chosen.waitFor();
  check((await chosen.getByLabel("Quantité · Rune Ra Vi").inputValue()) === "1", "1 Ra Vi counted on the chosen Gelano");
  await shot("chosen-item");

  step("Stop and start again without saving: the same session goes on");
  await page.getByRole("button", { name: "Arrêter" }).click();
  await page.getByRole("button", { name: "Lancer le suivi" }).click();
  await page.waitForTimeout(200);
  readings.push(unnamed(150), unnamed(149));
  await page.waitForFunction(() => document.querySelector('[aria-label="Forgemagie · Gelano"] input[aria-label="Quantité · Rune Ra Vi"]')?.value === "2");
  check((await chosen.count()) === 1, "one Gelano session with 2 Ra Vi");
  await page.getByRole("button", { name: "Arrêter" }).click();

  step("Resume the saved forgemagie from the history, use 2 more Ra Vi and save");
  const history = page.getByRole("table", { name: "Historique des crafts, forgemagies, brisages et ventes" });
  await history.getByRole("button", { name: `Reprendre le suivi · ${ITEM}` }).click();
  await page.waitForTimeout(200);
  readings.push(reading([99, 50, 17], [131, 0, 0]), reading([99, 50, 15], [131, 0, 0]));
  await page.waitForFunction((item) => document.querySelector(`[aria-label="Forgemagie · ${item}"] input[aria-label="Quantité · Rune Ra Vi"]`)?.value === "6", ITEM);
  await shot("resumed-from-history");
  await page.getByRole("button", { name: "Arrêter" }).click();
  await saveButton.first().click();
  const saved = (await storage(TRADES_KEY)).filter((entry) => entry.kind === "smithmagic" && entry.itemName === ITEM);
  check(saved.length === 1 && saved[0].amount === 36010, "the same history entry goes from 34 010 k to 36 010 k");
}
