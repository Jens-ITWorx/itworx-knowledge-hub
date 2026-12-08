# Voorkeuren en platformbeheer

## Persoonlijke instellingen

Op `/settings` kies je thema, datadichtheid, panelen, landingspagina en de volgorde
van navigatie en dashboardwidgets. Aangemelde gebruikers bewaren deze keuzes bij
hun account. Het scherm toont laden, opslaan, gesynchroniseerd, offline of een
versieconflict. Bij een conflict kun je de servervoorkeuren laden of je lokale
keuze opnieuw aanbieden. Gebruik de verplaatsknoppen met toetsenbord of touch;
slepen is een extra mogelijkheid.

## Beheerwerkruimten

`/admin` bevat het overzicht. De afzonderlijke onderdelen behandelen gebruikers,
toegang, integraties, inventaris, kennis, classificaties, achtergrondtaken,
back-ups, audit, platforminstellingen en systeeminformatie. Alleen bevoegde
beheerders hebben toegang. Een verborgen navigatielink vervangt geen API-controle.

Op `/admin/platform` bewaar je weergavenaam, locale, tijdzone, intakebeleid,
inventarisouderdom en verwachtingen voor externe backups. Verouderde formulieren
kunnen geen nieuwere serverversie overschrijven. Laad bij een conflict de actuele
waarden opnieuw voordat je wijzigingen opnieuw toepast.

De backupplanning en dagelijkse, wekelijkse en maandelijkse bewaaraantallen zijn
verwachtingen over operatorbeheer. Dit scherm start geen externe planner en voert
geen externe retentie uit. Handmatige backups verschijnen als duurzame taken op
`/admin/jobs`; de lokale backupdienst hanteert daarnaast haar geconfigureerde
retentie en respecteert beschermde backups. Zie [backup en herstel](18-backup-restore.md).

## Externe bronnen

Op `/admin/integrations` registreer je een unieke broncode, type, naam en verwacht
synchronisatie-interval. Inventarisbronnen worden automatisch geregistreerd bij
een geslaagde synchronisatie. Configuratie en waarnemingen zijn afzonderlijk:
een ingeschakelde bron is nog geen bewijs dat de laatste run geslaagd is.

De broncode `inventory:default` is gereserveerd voor de inventarisimporter en kan
niet handmatig worden geregistreerd. Uitschakelen van deze bron blokkeert volgende
imports. De importer controleert en vergrendelt de bron binnen dezelfde transactie
als de inventariswijziging: een eerder bevestigde uitschakeling wordt ook door een
reeds gestarte aanvraag gerespecteerd.

Een operator kan een geslaagde of mislukte externe run rapporteren met een
bekende recordtelling en correlatie-ID. Een onbekend aantal blijft leeg. Zo'n
rapportage is geen uitgevoerde verbindingstest. De hub voert externe synchronisatie
niet zelf uit en bewaart hier geen bronwachtwoorden. De interface toont de laatste
poging, laatste geslaagde poging en het tijdstip waarop gegevens zijn waargenomen.

## Taakvoortgang en operationeel bewijs

Een cursustag- of back-uptaak blijft op de server bestaan als je het tabblad sluit.
De detail-URL bevat het taak-ID. Annuleren stopt toekomstig werk zodra dat veilig
kan; reeds afgeronde pagina-updates blijven bewaard. Fouten en aantallen komen
uit opgeslagen serverstatus. Zie [achtergrondtaken](background-jobs.md).

Systeem- en deploymentinformatie tonen uitsluitend gemelde versie- en
runtimegegevens. Ontbrekend bewijs blijft onbekend. Gebruik het broncommit, de
image-identiteit en de toegepaste migraties samen wanneer je een release of
herstel beoordeelt. Een gezonde applicatiecontrole bewijst op zichzelf niet dat
de productieversie gelijk is aan de nieuwste repositoryversie.
