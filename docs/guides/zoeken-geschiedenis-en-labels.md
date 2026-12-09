# Zoeken, revisiegeschiedenis, verwijzingen en labels

Deze gids beschrijft de M3-functionaliteit: zoeken, revisiegeschiedenis bekijken en
herstellen, zien welke pagina's naar een pagina linken, labels, en het definitief
opruimen van de prullenbak. Geschreven voor redacteuren en beheerders.

## Zoeken

Open **Kennisbank** en typ een zoekterm in **Zoeken in de kennisbank**.
Druk op Enter om de bijbehorende documenten te zien. Op het startscherm kun je
ook direct een favoriet of recent gelezen document openen. De zoekingang
bovenaan de toepassing biedt toegang tot de andere domeinen.

Op een smal scherm open je de documentstructuur met **Kennisboom**. Sluit de
boom met Escape, de sluitknop of een tik naast het paneel. De opengeklapte
takken blijven beschikbaar als je de boom opnieuw opent.

- Zoeken doorzoekt titels, labels en de inhoud van pagina's. Een exacte titel of
  woordgroep weegt zwaarder mee dan een los woord dat toevallig ergens voorkomt.
- Zoeken is tolerant voor kleine typfouten in een titel (bijvoorbeeld
  "Trubleshootng" vindt nog steeds "Troubleshooting ...").
- Gebruik het filter **Label** om alleen pagina's met een specifiek label te tonen, of
  **Documenttype** om te filteren op bijvoorbeeld enkel runbooks.
- Zoekresultaten tonen nooit pagina's die in de prullenbak staan.
- Een fragment van de gevonden tekst wordt getoond, met de gevonden term vet en
  gemarkeerd. Heeft een resultaat ook een samenvatting, dan staan samenvatting en
  fragment allebei in beeld.
- Boven elk kennisresultaat staat waar het document in de kennisboom staat, bijvoorbeeld
  "School / Netwerken". Zo onderscheid je documenten met dezelfde titel. Begint het pad
  met "…", dan is een hoger gelegen pagina niet zichtbaar voor je (bijvoorbeeld omdat ze
  in de prullenbak staat) of ligt het document meer dan 25 niveaus diep.
- Tekst in zoekresultaten wordt altijd als gewone tekst getoond, ook als een titel of
  fragment HTML- of scriptcode bevat.

## Labels

- Voeg labels toe aan een pagina via het veld **Labels** in de bewerkpagina, gescheiden
  door komma's (bijvoorbeeld `netwerk, archief`).
- Labels worden getoond als chips bovenaan de pagina.
- Klik in de zoekpagina op het filterveld **Label** en typ de naam van een label om
  alleen pagina's met dat label te zien.

### Labels beheren (Kennisbank → Labels)

**Kennisbank → Labels** toont alle labels met het aantal pagina's (en hoeveel daarvan in
de prullenbak liggen). Hoofdletters tellen niet: `docker` en `Docker` zijn hetzelfde
label en worden getoond zoals ze het vaakst geschreven zijn.

Redacteurs en beheerders kunnen labels in de hele kennisbank aanpassen:

- **Hernoemen**: geef het label een nieuwe naam, of verander alleen de hoofdletters.
- **Samenvoegen**: vink twee of meer labels aan, kies **… labels samenvoegen** en geef
  de naam van het gecombineerde label.
- **Verwijderen**: haal het label weg van alle pagina's.

Je ziet altijd eerst **hoeveel pagina's** veranderen en een paar titels. Pas na
**Bevestigen** gebeurt de wijziging, in één keer voor alle pagina's. Een labelwijziging
maakt geen nieuwe paginaversie, maar staat wel in het auditlogboek en onder **Recente
labelbewerkingen**.

**Ongedaan maken** zet de oude labels terug. Pagina's waarvan je de labels daarna nog
hebt aangepast, blijven ongemoeid: de melding zegt hoeveel pagina's zo overgeslagen
werden. Een bewerking kan één keer ongedaan gemaakt worden.

### Een hele tak in één keer wijzigen (Tak bewerken)

Wil je een pagina **en alle pagina's eronder** tegelijk aanpassen? Bijvoorbeeld je
geïmporteerde LeafWiki-pagina's van **Concept** naar **Actief** zetten, of een hele map
voor RAGcore markeren met `rag:publish`? Open de bovenste pagina en kies **Meer
pagina-acties** (de knop met de drie puntjes) → **Tak bewerken**. Dat kan alleen als
redacteur of beheerder.

1. Kies wat je wilt doen:
   - **Status wijzigen**: kies de nieuwe status;
   - **Labels toevoegen** of **Labels verwijderen**: typ de labels, gescheiden door
     komma's (maximaal 10).
2. Klik op **Voorbeeld bekijken**. Je ziet hoeveel pagina's van de tak veranderen en een
   paar titels. Er is dan nog niets gewijzigd.
3. Klik op **Toepassen op … pagina's**. Alles gebeurt in één keer, of niets.

Goed om te weten:

- Pagina's in de prullenbak, en alles wat eronder hangt, blijven ongemoeid.
- Een **statuswijziging** maakt per pagina een nieuwe versie in de revisiegeschiedenis,
  met de vermelding "via takbewerking". Een **labelwijziging** maakt geen nieuwe versie.
- Een pagina die al 25 labels heeft, krijgt er geen bij; de melding zegt hoeveel
  pagina's zo overgeslagen werden.
- Een tak van meer dan 2000 pagina's moet je in kleinere stukken doen.
- Direct na het toepassen kan je **Ongedaan maken**. Later kan dat nog via
  **Kennisbank → Labels → Recente takbewerkingen**. Pagina's die je intussen opnieuw
  hebt aangepast, worden nooit overschreven; de melding zegt hoeveel er zo
  overgeslagen werden.
- Elke takbewerking en elke ongedaanmaking staat in het auditlogboek.

## Revisiegeschiedenis

Elke publicatie van een pagina bewaart de vorige inhoud als een onveranderlijke
revisie — niets gaat ooit verloren, ook niet wanneer u een pagina hersteld naar een
oudere versie.

1. Open een pagina en klap **Revisiegeschiedenis** open, onderaan de pagina.
2. Klik op een revisie om de inhoud van dat moment te bekijken.
3. Klik op **Deze revisie herstellen** om die inhoud opnieuw te publiceren als de
   nieuwste versie. De versie die u zojuist verliet, blijft ook bewaard als revisie —
   er wordt nooit geschiedenis overschreven of verwijderd.

## Pagina's die hierheen linken

Klap **Pagina's die hierheen linken** open, onderaan een pagina, om te zien welke
andere pagina's naar deze pagina verwijzen via een `[[interne link]]`. Deze lijst blijft
correct nadat de huidige pagina van titel, locatie in de boom, of URL-pad verandert.

## Prullenbak definitief opruimen (alleen beheerder)

Een pagina die naar de prullenbak is verplaatst, blijft daar minstens 30 dagen bewaard
en is binnen die periode altijd herstelbaar. Na die periode kan een beheerder de
prullenbak definitief opruimen via `POST /api/v1/admin/trash/purge` (de webinterface
hiervoor volgt in een latere milestone; de API is al volledig functioneel en getest).

- Alleen pagina's waarvan de bewaarperiode al verstreken is, worden verwijderd.
- Een pagina die nog binnen de bewaarperiode valt, blijft ongemoeid — er is geen manier
  om die termijn via deze aanroep te omzeilen.
- Dit is de enige plaats in de toepassing waar inhoud definitief en onomkeerbaar
  verdwijnt; de gewone webinterface heeft hiervoor geen knop.
