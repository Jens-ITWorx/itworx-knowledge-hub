# Documenten toevoegen via intake

De intake is beschikbaar zodra de beheerder de functie in de serverconfiguratie
heeft ingeschakeld. Meld u aan als redacteur en open **Intake** in het menu.

1. Vul een documenttitel in en kies het documenttype.
2. Kies een PDF-, Word-, Markdown- of tekstbestand van maximaal 100 MB.
3. Voeg bij een PDF of Word-document liefst een korte inhoudelijke toelichting toe.
   Bij een klein tekst- of Markdownbestand kan de inhoud automatisch de
   conceptpagina vullen.
4. Klik **Document toevoegen**. Het origineel wordt als bijlage opgeslagen en het
   voorstel verschijnt in de beoordelingswachtrij.
5. Open **Bekijk voorstel**, controleer de bron, conceptinhoud en bestemming.
   Keur het voorstel afzonderlijk goed en bevestig daarna **Publiceren**.

Een mislukte upload kan in hetzelfde formulier worden hervat zonder een tweede
voorstel aan te maken. Na een paginaverversing blijft een onafgewerkt voorstel in
de wachtrij zichtbaar. Het oorspronkelijke bestand blijft bewaard; de toepassing
claimt geen automatische tekstextractie uit PDF of Word en geen AI-analyse van
handmatig toegevoegde bestanden.

## Later toevoegen vanuit ChatGPT

Dezelfde beveiligde `/api/v1/ingestion-proposals`-route is bedoeld voor een
**aparte MCP-service**. Die service kan namens een beperkt serviceaccount een
voorstel en bronbestanden indienen. De browsergebruiker beoordeelt en publiceert
het resultaat in dit platform. De MCP-service, HTTPS-toegang en het bijbehorende
serviceaccount zijn aparte installatie- en verificatiestappen; het inschakelen
van de intake alleen maakt ChatGPT-bijlagen nog niet rechtstreeks beschikbaar.

## Documenten uit Gitea (alleen lezen)

Een beheerder kan Gitea-repositories koppelen in **Beheer → Integraties →
Gitea-documenten**. Daarna verschijnen de geselecteerde Markdown-bestanden als pagina's
in de kennisbank, onder een pagina **Gitea · eigenaar/naam**. Standaard zijn dat
`README.md` en alles onder `docs/`.

- **Koppelen**: geef de repository op als `eigenaar/naam`. Je kan ook een branch en
  eigen padpatronen opgeven, één per regel, bijvoorbeeld `handleidingen/**/*.md`. De
  hub controleert meteen of de repository leesbaar is.
- **Was Gitea onbereikbaar**, dan probeert de kennisbank het automatisch opnieuw na
  15 minuten, 30 minuten, 1 uur en 2 uur, in plaats van 6 uur te wachten. Bij andere
  fouten, zoals een ingetrokken token, wacht ze wel tot de volgende gewone ronde.
- **Synchroniseren** gebeurt automatisch (standaard elke 6 uur) of met **Nu
  synchroniseren**. De voortgang zie je onder **Taken**. Na afloop toont de bron hoeveel
  pagina's nieuw, bijgewerkt, ongewijzigd, verwijderd of overgeslagen waren.
  Overgeslagen worden bestanden groter dan 512 kB, bestanden die geen geldige UTF-8-tekst
  zijn, en bestanden waarin de markeringen `managed-source` of `user-notes` als losse
  regel buiten een codeblok staan. Een al gespiegelde pagina blijft dan op haar laatste
  geldige versie staan. Documentatie die de markeringen in een codeblok of tussen
  backticks toont, wordt wel gewoon gespiegeld.
  Zijn er bestanden overgeslagen, open dan **Overgeslagen bestanden bekijken** bij de
  bron. Je ziet per bestand het pad en de reden (maximaal 20). Bij een bron die nog niet
  opnieuw gesynchroniseerd is sinds deze functie bestaat, staat daar een tip om opnieuw
  te synchroniseren.
- **Op de pagina** staat bovenaan **Uit Gitea**, met het pad, de versie en een link
  naar het bestand in Gitea.
  - De titel en de tekst uit het bestand pas je in Gitea aan.
  - Hier kan je zelf **eigen notities**, labels, type en status toevoegen; die blijven
    bij elke synchronisatie behouden.
- **Conflict**: werd het brondeel toch in de kennisbank gewijzigd (bijvoorbeeld door een
  oude versie terug te zetten), dan wordt die pagina niet meer bijgewerkt en meldt de
  bron een conflict. Je kiest dan zelf:
  - **Gitea-versie overnemen** (bij de volgende synchronisatie);
  - **Loskoppelen**: de pagina blijft dan als gewone pagina bestaan.
- **Verwijderd in Gitea**: de pagina gaat naar de prullenbak en komt terug als het
  bestand terugkomt. Een pagina die je zelf in de prullenbak legt, haalt de
  synchronisatie niet terug.

Afbeeldingen en relatieve links tussen bestanden in de repository worden niet omgezet;
open die via de link naar Gitea.
