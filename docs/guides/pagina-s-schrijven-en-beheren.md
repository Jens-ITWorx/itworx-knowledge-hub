# Pagina's schrijven, bewerken en beheren

Deze gids beschrijft de M2-functionaliteit: de kennisboom, pagina's aanmaken en
bewerken, sjablonen, interne links, concepten (autosave) en de prullenbak. Geschreven
voor redacteuren en beheerders die dagelijks inhoud beheren.

## De kennisboom

- De kennisboom staat links in de zijbalk en toont eerst alleen de hoofdpagina's.
  Onderliggende pagina's worden pas opgehaald wanneer u een tak openklapt — ook een
  boom met tienduizenden pagina's blijft zo direct bruikbaar.
- Klik op een pagina om ze te openen. Klik op het driehoekje om een tak met
  subpagina's open of dicht te klappen.
- Op een smal (mobiel) scherm is de zijbalk standaard verborgen. Gebruik de
  knop "Navigatie" bovenaan om de kennisboom en de knop "Nieuwe pagina" te openen; ze
  sluit automatisch zodra u een pagina kiest, zodat er op mobiel altijd maar één
  hoofdvenster tegelijk zichtbaar is.

## Een pagina aanmaken

1. Klik op **Nieuwe pagina** (zijbalk, of via **Subpagina maken** op een bestaande
   pagina om er meteen een onderliggende pagina van te maken).
2. Vul een titel in.
3. Kies optioneel een **sjabloon**: Studienotitie, Runbook, Architectuurbeslissing
   (ADR), Probleemoplossing, Naslag (begrippen, voorbeelden, grenzen en bronnen) of
   Oefening (leerdoel, vereisten, opdracht, verwacht resultaat en validatie). Een sjabloon vult de inhoud met een bruikbare
   startstructuur; u kunt die nadien vrij aanpassen. Kiest u geen sjabloon, dan schrijft
   u vrije Markdown-inhoud.
4. Klik op **Pagina publiceren**.

Een nieuwe pagina is direct zichtbaar voor iedereen met leesrechten op die plaats in de
boom.

> **V2-R1-update (2026-08-03):** voegt u vóór de eerste publicatie een bijlage toe aan
> een nieuwe pagina (via de werkbalk of door een bestand in de editor te slepen), dan
> gebeurt dat nu volledig veilig: het bestand wordt meteen definitief opgeslagen en op
> de cursorpositie ingevoegd, en pas bij **Publiceren** wordt de pagina in één stap
> zichtbaar — inclusief alle al toegevoegde bijlagen. Mislukt een upload, dan blijft de
> pagina onzichtbaar en kunt u het gewoon opnieuw proberen; eerder gelukte bijlagen
> gaan niet verloren. Er bestaat dus geen tussentoestand meer met een zichtbare pagina
> en een kapotte bijlagelink. Zie `docs/adr/ADR-025-v2-r1-data-integrity-remediation.md`.

## Een pagina bewerken

1. Open de pagina en klik op **Bewerken**.
2. Pas titel, inhoud, documenttype of status aan.
3. Klik op **Wijzigingen publiceren**.

Elke publicatie verhoogt de revisie van de pagina. De vorige inhoud blijft bewaard —
volledige revisiegeschiedenis met terugzetten volgt in M3.

### Versieconflicten

Als iemand anders de pagina publiceerde terwijl u aan het bewerken was, toont de
toepassing dat expliciet in plaats van de wijziging van de ander stilzwijgend te
overschrijven: u kiest dan tussen **Gebruik gepubliceerde versie** (uw bewerkvenster
wordt bijgewerkt met de nieuwste inhoud) of **Behoud mijn versie (overschrijven)** (uw
tekst wordt alsnog gepubliceerd, bovenop de nieuwste revisie). Niets gaat verloren: uw
getypte tekst blijft zichtbaar totdat u zelf kiest.

## Concepten (automatisch opslaan)

Terwijl u schrijft, wordt uw werk enkele seconden na elke wijziging automatisch
opgeslagen als een persoonlijk concept — zichtbaar alleen voor uzelf, nooit voor andere
gebruikers, en het overschrijft nooit de gepubliceerde pagina. Sluit u de browser per
ongeluk of navigeert u weg, dan biedt de toepassing bij het opnieuw openen van de
bewerkpagina aan om dat concept terug te laden.

## Interne links

Verwijs naar een andere pagina met dubbele blokhaken en de paginatitel:
`[[Titel van de doelpagina]]`. Bij publicatie herkent de toepassing deze verwijzing en
koppelt ze aan de betreffende pagina — niet aan de tekst. Wordt de doelpagina later
hernoemd of verplaatst, dan blijft de link naar dezelfde pagina wijzen.

- Bestaat er geen pagina met die titel, of zijn er meerdere pagina's met dezelfde titel,
  dan blijft de tekst gewoon zichtbaar als platte tekst (`[[Titel]]`) in plaats van een
  klikbare link — er wordt nooit een kapotte of verkeerde link gemaakt.
- Gebruik `[[Titel|Zichtbare tekst]]` om een andere weergavetekst dan de paginatitel te
  tonen.

## Pagina's verplaatsen, ordenen, naar de prullenbak en herstellen

- Een pagina naar de prullenbak verplaatsen kan via **Naar prullenbak** op de
  paginaweergave. De pagina verdwijnt uit de kennisboom, maar wordt niet definitief
  verwijderd.
- **Herstellen** haalt een pagina terug uit de prullenbak.
- Een pagina in de prullenbak kan niet bewerkt worden totdat ze hersteld is.
- **Verplaatsen** (in het menu **Meer pagina-acties**) opent een kiezer voor de nieuwe
  ouder. Je kunt per niveau doorklikken met de pijlknop naast een pagina, meer
  bestemmingen laden als een niveau lang is, of op titel zoeken (minstens 2 tekens).
  Kies de bestemming met het keuzerondje en bevestig met **Pagina verplaatsen**. De
  pagina zelf wordt nooit als bestemming aangeboden; een verplaatsing onder een eigen
  subpagina weigert de server.
- In de kennisboom kunnen redacteurs via **Acties voor …** een pagina één positie omhoog
  of omlaag zetten of naar de kennisbankroot verplaatsen. Slepen en neerzetten werkt ook,
  maar is nooit nodig.
- Open je een pagina via een link, een zoekresultaat of de knoppen terug/vooruit van de
  browser, dan klapt de kennisboom automatisch open tot die pagina en scrolt ze in beeld.
  De toetsenbordfocus blijft waar ze was. Takken die je daarna zelf inklapt, blijven
  ingeklapt.

## Inhoudelijke controle

Onder de titel van elke pagina staat of de inhoud gecontroleerd is. Dat staat los van de
documentstatus (Concept, Actief, …):

- **Nog niet inhoudelijk gecontroleerd**: niemand heeft een versie bevestigd.
- **Inhoudelijk gecontroleerd door … (revisie N)**: de huidige versie is nagelezen.
- **Controle verouderd**: een oudere revisie is nagelezen, maar de pagina is daarna
  gewijzigd. De melding noemt beide revisienummers.

Redacteurs en beheerders zien de knop **Revisie N als gecontroleerd markeren**. De
bevestiging geldt alleen voor de versie die je op dat moment leest. Heeft iemand de
pagina intussen gewijzigd, dan wordt de bevestiging geweigerd en kun je eerst de nieuwe
versie laden. Een controle maakt geen nieuwe revisie, staat in het auditlogboek en kan
niet door een serviceaccount gebeuren. Bestaande pagina's staan na de update op "nog
niet inhoudelijk gecontroleerd".

### Overzicht: welke pagina's moet ik nakijken?

**Kennisbank → Herziening** verzamelt de pagina's die een controle verdienen, in drie
lijsten:

- **Gewijzigd sinds review**: er is een nieuwe versie gepubliceerd na de laatste
  controle. Hier begin je best.
- **Nooit nagekeken**: de pagina werd nog nooit als gecontroleerd gemarkeerd.
- **Review verouderd**: de huidige versie werd meer dan 180 dagen geleden nagekeken.

Elke lijst toont het aantal, de map waarin de pagina staat en wanneer ze gewijzigd en
nagekeken werd. Open een pagina en markeer daar de revisie als gecontroleerd; daarna
verdwijnt ze uit de lijst. Pagina's in de prullenbak tellen niet mee.

## Lezen: inhoudsopgave en breedte van de kennisboom

- Heeft een pagina minstens twee tussenkoppen, dan verschijnt **Op deze pagina**. Op
  een breed scherm staat die naast de tekst en blijft ze in beeld tijdens het scrollen.
  Op smallere schermen is het een inklapbaar blok boven de tekst. Een link brengt je
  naar die kop en zet de toetsenbordfocus daar. Het deel dat je aan het lezen bent,
  wordt vet gemarkeerd met een streep ervoor.
- Brede tabellen en codeblokken scrollen horizontaal. Je kunt ze met Tab bereiken en
  dan met de pijltoetsen verschuiven.
- Op een computerscherm sleep je de lijn tussen de kennisboom en de pagina om de boom
  breder of smaller te maken (260 tot 500 pixels). Met het toetsenbord: Tab naar de lijn
  **Breedte kennisboom**, dan pijl links/rechts (met Shift in grotere stappen), Home of
  End. De breedte wordt per gebruiker bewaard. Op een smal scherm opent de kennisboom
  als zijpaneel en is er geen lijn.

## Favorieten en recente pagina's

Favorieten en recente pagina's zijn persoonlijk. Ze worden op de server bewaard, dus je
ziet dezelfde lijsten in elke browser en op elk toestel. Andere gebruikers zien jouw
lijsten niet.

- Op elke pagina staat rechts bovenaan **Aan favorieten toevoegen** of **Uit favorieten
  verwijderen**. Dat kan ook met de rol Lezer. In de kennisboom vind je dezelfde actie in
  het menu **Acties voor …** (alleen voor redacteurs).
- Een favoriet toevoegen of verwijderen wijzigt de pagina niet: er komt geen nieuwe
  revisie en de labels blijven gelijk.
- Elke pagina die je opent, komt bovenaan bij **Recent** op de startpagina van de
  Kennisbank. Er worden maximaal 50 pagina's bijgehouden.
- Een pagina in de prullenbak verdwijnt uit beide lijsten. Wordt ze hersteld, dan komt ze
  terug.
- Heb je de lijst intussen in een ander tabblad gewijzigd, dan leest de toepassing de
  actuele lijst opnieuw en voert ze je wijziging één keer opnieuw uit. Lukt dat niet, dan
  krijg je een melding en probeer je het nog eens.

### Eerdere favorieten overnemen

Vroeger was een favoriet een gedeeld label `favorite` op de pagina, en stonden recente
pagina's alleen in je browser. Op de startpagina van de Kennisbank verschijnt daarom
eenmalig **Eerdere favorieten en recente pagina's overnemen**:

- **Overnemen in mijn lijsten** zet de pagina's met het gedeelde label en de recente
  pagina's uit deze browser in jouw persoonlijke lijsten. Pagina's die niet meer bestaan
  of in de prullenbak staan, worden overgeslagen en geteld.
- **Niet overnemen** verbergt het voorstel in deze browser.
- In beide gevallen wordt niets verwijderd: het label `favorite` blijft op de pagina's
  staan en kan via **Metadata** gewoon beheerd worden.

## Toegankelijkheid

Elke actie in dit hoofdstuk — pagina's aanmaken, bewerken, publiceren, naar de
prullenbak verplaatsen, herstellen en tussen schrijf-/voorbeeldweergave wisselen — is
volledig met het toetsenbord te bedienen en voldoet aan WCAG 2.2 AA (geverifieerd met
axe-core tegen de echte, draaiende toepassing, op zowel een desktop- als een
mobiel-viewport).

De inhoudsopgave, de breedte van de kennisboom, de verplaatskiezer en de favorieten- en
overname-acties zijn met het toetsenbord bedienbaar opgebouwd, maar zijn nog niet met axe-core in een echte browser gecontroleerd.
Dat gebeurt in de afsluitende M10-kwaliteitsronde.
