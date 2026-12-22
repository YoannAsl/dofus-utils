const ITEM = "Bottes Lunaires";
const INGREDIENT_PRICE = "100";
const RECIPE_RESPONSE = /api\.dofusdb\.fr\/recipes\/\d+/;
const PRICES_KEY = "dofus-fm-item-prices-v1";

async function pickEquipment(page, label) {
  await page.getByLabel(label).fill(ITEM);
  const option = page.getByRole("button", { name: new RegExp(`^${ITEM} Niv\\.`) }).first();
  await option.waitFor({ timeout: 20_000 });
  await option.click();
}

export default async function ({ page, base, step, shot, aria, storage, save, check }) {
  step("Open Brisage with no price saved at all");
  await page.goto(`${base}/brisage`);
  await page.getByLabel("Objet à briser").waitFor();

  step(`Pick "${ITEM}" in the calculator while its ingredients have no price`);
  const firstRecipe = page.waitForResponse(RECIPE_RESPONSE, { timeout: 20_000 });
  await pickEquipment(page, "Objet à briser");
  await firstRecipe;
  await page.getByRole("table", { name: "Runes par caractéristique" }).locator("tbody tr").first().waitFor();
  await page.waitForTimeout(500);
  check((await page.locator("#shatterPrice").inputValue()) === "", "with unpriced ingredients, the calculator leaves the item price empty");
  check(!Object.keys((await storage(PRICES_KEY)) ?? {}).length, `${PRICES_KEY} stays empty when the recipe cost is incomplete`);
  await shot("calculator-no-ingredient-prices");

  step(`Open Équipements, search "${ITEM}" and open it from the catalogue`);
  await page.goto(`${base}/equipements`);
  await page.locator("#marketSearch").fill(ITEM);
  const catalogue = page.getByRole("table", { name: "Catalogue des objets" });
  const row = catalogue.getByRole("button", { name: new RegExp(`${ITEM}$`) }).first();
  await row.waitFor({ timeout: 20_000 });
  await row.click();
  const detail = page.getByRole("region", { name: ITEM }).or(page.locator("[aria-labelledby=marketItemName]"));
  const ingredients = page.getByRole("table", { name: "Ingrédients de la recette" });
  await ingredients.waitFor({ timeout: 20_000 });
  const idText = (await detail.getByText(/n°\d+/).textContent()) ?? "";
  const itemId = idText.match(/n°(\d+)/)?.[1];
  check(Boolean(itemId), `the detail card shows the item id n°${itemId}`);

  step(`Price every ingredient at ${INGREDIENT_PRICE} k`);
  const inputs = ingredients.getByRole("textbox", { name: /^Prix unitaire · / });
  const count = await inputs.count();
  check(count > 0, `${count} ingredient price inputs`);
  for (let index = 0; index < count; index++) {
    await inputs.nth(index).fill(INGREDIENT_PRICE);
    await inputs.nth(index).press("Tab");
  }
  const status = detail.getByRole("status");
  await status.getByText(/^Coût de craft · /).waitFor();
  const statusText = (await status.textContent()) ?? "";
  const craftCost = Number(statusText.replace(/[^\d]/g, ""));
  check(craftCost > 0, `the recipe status reads "${statusText.trim()}"`);
  check((await page.locator("#marketItemPrice").inputValue()) === "", "the item's own HDV price is still empty");
  await aria("recipe", ingredients);
  await shot("ingredients-priced");

  step(`On Suivi des objets, choose Brisage and pick "${ITEM}": Coût unitaire (k) fills with the craft cost`);
  await page.goto(`${base}/ventes`);
  await page.getByRole("radio", { name: "Brisage (runes)" }).click();
  await pickEquipment(page, "Objet brisé");
  const unitCost = page.getByLabel("Coût unitaire (k)");
  await page.waitForFunction(
    ([selectorValue]) => [...document.querySelectorAll("input")].some((input) => input.value === selectorValue),
    [String(craftCost)],
    { timeout: 20_000 },
  );
  check(Number((await unitCost.inputValue()).replace(/[^\d]/g, "")) === craftCost, `Coût unitaire (k) is ${craftCost}, the craft cost`);
  check(!(await storage(PRICES_KEY))?.[itemId], "the log form does not save a price for the item");
  await shot("log-prefilled");

  step(`Pick "${ITEM}" in the calculator: the profit is counted against the craft cost, and no price is saved`);
  await page.goto(`${base}/brisage`);
  await pickEquipment(page, "Objet à briser");
  const runes = page.getByRole("table", { name: "Runes par caractéristique" });
  const runePrices = runes.getByRole("textbox", { name: /^Prix HDV .* \(kamas par unité\)$/ });
  await runePrices.first().waitFor({ timeout: 20_000 });
  const runeCount = await runePrices.count();
  for (let index = 0; index < runeCount; index++) {
    await runePrices.nth(index).fill("100");
    await runePrices.nth(index).press("Tab");
  }
  const basis = page.getByText(/^Par rapport au coût de craft : /);
  await basis.waitFor({ timeout: 20_000 });
  const basisText = (await basis.textContent()) ?? "";
  check(Number(basisText.replace(/[^\d]/g, "")) === craftCost, `the profit reads "${basisText.trim()}"`);
  check((await page.locator("#shatterPrice").inputValue()) === "", "#shatterPrice stays empty");
  check(!(await storage(PRICES_KEY))?.[itemId], "the calculator does not save a price for the item");
  await shot("calculator-craft-cost");

  step("Type a price: it is saved and replaces the craft cost");
  await page.locator("#shatterPrice").fill("1234");
  await page.locator("#shatterPrice").press("Tab");
  await basis.waitFor({ state: "hidden" });
  const prices = await storage(PRICES_KEY);
  await save("item-prices.json", prices);
  check(prices?.[itemId] === 1234, `${PRICES_KEY}[${itemId}] is 1234`);
  await shot("calculator-typed-price");
}
