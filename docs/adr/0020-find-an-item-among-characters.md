# 20. Find which character has an item

Status: accepted. Extends [ADR 12](0012-native-windows-app.md) and [ADR 19](0019-multiple-accounts.md).

## Context

The user has items spread over several characters, each with an inventory and a bank of up to about 1,800 items. The game shows pictures and quantities, not names. The app only reads the screen.

## Decision

- While a Dofus window with a character name is in front, the app looks for the grid of an « Inventaire » or « Banque » panel and keeps each whole cell it sees: the picture, the quantity and the time. Cells that are cut or covered are left out.
- A wanted item is found by comparing its DofusDB icon with the kept pictures. Items are not named while reading, so no icon is downloaded in bulk. Only the icon of the searched item is fetched, once, then kept on disk.
- The words « Inventaire », « Banque », the search field, the sort and the category go through Windows OCR. Quantities are compared with pictures of the game's ten digits.

### Quantities

A quantity is shown only when every digit is clear and nothing looks like one more digit after it. Otherwise it is « Quantité non lue », next to the picture of the cell. Cells under 44 pixels are never read. About a quarter of the numbers stay unread, mostly on light icons.

### Several views of one list

- With no sort, no category and an empty search, the view is a piece of the whole tab. It is lined up with the kept list by its run of pictures. The rows it shows replace the kept ones, and the others keep their own time.
- With a sort, a category or a search, a view adds and updates items but never removes one.
- Each tab of the inventory and of the bank is a list of its own. When several tabs hold the item, the one seen last is used.

### Sure and uncertain

- Some items share a shape and differ only by tint, and some share the same picture. A match is sure only when shape and tint are both close and no other item in the catalogue has the same icon. The others show « À vérifier », and only when the same list has no sure match.
- The page says « Pas vu », never that a character does not have the item, because a list is rarely seen whole. The list of characters gives the time of the last reading of each inventory and bank, including for characters that were read but are not open.
- A result says « Pas ouvert » when its character has no window, and cannot be clicked.

### Storage

Readings are files, one per character, in `objets-personnages`. The database is unchanged. A damaged file is ignored and costs only that character's readings.

## Consequences

- Opening and scrolling a list once is needed before anything is found in it.
- Two items with nearly the same picture and an unread quantity can be kept as one.
- An item moved away without reopening the list still shows, with its old time.
- The reading was measured on seven captures from one screen, taken on a Mac. A change of the game's interface or font needs new measures.
