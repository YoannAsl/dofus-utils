const ITEM = "Bottes Lunaires";

async function pickItem(page, label) {
  await page.getByLabel(label, { exact: true }).fill(ITEM);
  const option = page.getByRole("button", { name: new RegExp(`^${ITEM} Niv\\.`) }).first();
  await option.waitFor({ timeout: 20_000 });
  await option.click();
}

export default async function ({ page, base, step, shot, aria, storage, save, check }) {
  step("Open Suivi des objets and record a craft of 2 for 60 000 k");
  await page.goto(`${base}/ventes`);
  await pickItem(page, "Objet");
  await page.locator("#tradeQuantity").fill("2");
  await page.getByLabel("Coût total (k)").fill("60000");
  await page.getByRole("button", { name: "Enregistrer le craft" }).click();
  const ledger = page.getByRole("table", { name: "Bilan par objet" });
  await ledger.getByRole("button", { name: `Noter un brisage de ${ITEM}` }).waitFor();

  step("Noter un brisage on the item's row: the form takes the 2 in stock at 30 000 k each");
  await ledger.getByRole("button", { name: `Noter un brisage de ${ITEM}` }).click();
  await page.getByLabel("Objet brisé").waitFor();
  check((await page.locator("#brisageQuantity").inputValue()) === "2", "quantity is the stock, 2");
  check((await page.getByLabel("Coût unitaire (k)").inputValue()) === "30000", "unit cost is the craft cost per item, 30 000");

  step("Enter 30 × Rune Fo and a coefficient of 120");
  await page.locator("#brisageCoefficient").fill("120");
  await page.getByPlaceholder("Rune Fo").first().fill("Rune Fo");
  await page.locator('input[id^="brisageRuneQty-"]').first().fill("30");
  const preview = page.getByRole("status").filter({ hasText: "Coût" });
  await preview.waitFor();
  check((await preview.innerText()).replace(/\s/g, "").includes("Coût60000k"), "preview shows Coût 60 000 k");
  await shot("form-filled");

  step("Click Enregistrer le brisage");
  await page.getByRole("button", { name: "Enregistrer le brisage" }).click();
  const history = page.getByRole("table", { name: "Historique des crafts, forgemagies, brisages et ventes" });
  await history.getByText("Brisage", { exact: true }).waitFor();
  const row = ledger.locator("tbody tr").filter({ hasText: ITEM });
  const cells = (await row.locator("td").allInnerTexts()).map((text) => text.replace(/\s/g, ""));
  check(cells[1] === "2" && cells[3] === "2" && cells[4].startsWith("0"), `the item row shows 2 crafted, 2 shattered, 0 in stock (${cells.slice(1, 5).join(" | ")})`);
  check(!(await ledger.getByText("+").filter({ hasText: "d’achat" }).count()), "no purchase is counted for items taken from stock");
  await aria("ledger", ledger);
  await aria("history", history);
  await shot("saved");

  step("Reload: the entry must come back from storage");
  await page.reload();
  await history.getByText("Brisage", { exact: true }).waitFor();
  const stored = await storage("dofus-brisage-log-v1");
  await save("dofus-brisage-log-v1.json", stored);
  check(Array.isArray(stored) && stored.length === 1, "dofus-brisage-log-v1 holds one entry");
  check(stored[0].quantity === 2 && stored[0].unitCost === 30000 && stored[0].coefficient === 120, "stored quantity, cost and coefficient match the form");
  check(stored[0].runes.length === 1 && stored[0].runes[0].quantity === 30, "stored runes are 30 × one rune");

  step("Delete the brisage from the history");
  const shatterRow = history.locator("tbody tr").filter({ has: page.getByText("Brisage", { exact: true }) });
  await shatterRow.getByRole("button", { name: `Supprimer · ${ITEM}` }).click();
  const confirm = page.getByRole("alertdialog", { name: "Supprimer ce brisage ?" });
  await confirm.waitFor();
  await shot("confirm-delete");
  await confirm.getByRole("button", { name: "Supprimer", exact: true }).click();
  await shatterRow.waitFor({ state: "detached" });
  const after = await storage("dofus-brisage-log-v1");
  check(Array.isArray(after) && after.length === 0, "dofus-brisage-log-v1 is empty after delete");
  const restocked = (await row.locator("td").nth(4).innerText()).replace(/\s/g, "");
  check(restocked.startsWith("2"), `the 2 items are back in stock (${restocked})`);
  await shot("deleted");
}
