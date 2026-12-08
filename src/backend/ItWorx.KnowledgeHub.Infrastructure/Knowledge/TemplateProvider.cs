using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Infrastructure.Knowledge;

/// <summary>
/// The built-in document templates: the four M2 templates (docs/27-acceptance-matrix.md,
/// M2-A06) plus reference and exercise (M10 L08). The M2 ones are sourced from
/// <c>product/templates/*.md</c>. Embedded as code rather than read from disk at
/// runtime, so the production image does not need to ship the repository's
/// <c>product/</c> directory. The structured YAML frontmatter in the source files
/// (status, owner, risk level, ...) is intentionally not reproduced here: that typed
/// metadata belongs to the profile records introduced in M5
/// (docs/16-runbooks-and-adrs.md); M2 pages carry only Markdown body content plus the
/// coarse <see cref="DocumentType"/>/<see cref="DocumentStatus"/> already on
/// <see cref="Page"/>.
/// </summary>
public sealed class TemplateProvider : ITemplateProvider
{
    private static readonly IReadOnlyList<PageTemplate> Templates =
    [
        new PageTemplate(
            "study-note",
            "Studienotitie",
            "Kernidee, begrippen, uitleg en voorbeelden voor een leeronderwerp.",
            DocumentType.StudyNote,
            """
            # {{title}}

            ## Kernidee

            ## Belangrijkste begrippen

            ## Uitleg

            ## Voorbeeld

            ## Te onthouden

            ## Bronnen en gerelateerde pagina's
            """),
        new PageTemplate(
            "runbook",
            "Runbook",
            "Doel, vereisten, stappen, validatie en rollback voor een operationele procedure.",
            DocumentType.Runbook,
            """
            # {{title}}

            ## Doel

            ## Toepassingsgebied

            ## Vereisten

            - [ ]

            ## Stappen

            1.

            ## Validatie

            - [ ]

            ## Rollback

            1.

            ## Bekende risico's

            ## Wijzigingslog
            """),
        new PageTemplate(
            "architecture-decision",
            "Architectuurbeslissing (ADR)",
            "Context, opties, beslissing en gevolgen voor een architecturale keuze.",
            DocumentType.ArchitectureDecision,
            """
            # {{title}}

            ## Context

            ## Beslissingscriteria

            ## Overwogen opties

            ### Optie A

            ### Optie B

            ## Beslissing

            ## Gevolgen

            ### Positief

            ### Negatief en risico's

            ## Validatie
            """),
        new PageTemplate(
            "troubleshooting",
            "Probleemoplossing",
            "Symptomen, diagnose, oplossing en escalatie voor een bekend probleem.",
            DocumentType.Troubleshooting,
            """
            # {{title}}

            ## Symptomen

            ## Impact

            ## Snelle diagnose

            ## Waarschijnlijke oorzaken

            ## Stapsgewijze oplossing

            ## Validatie

            ## Escalatie

            ## Preventie

            ## Gerelateerde incidenten en pagina's
            """),
        new PageTemplate(
            "reference",
            "Naslag",
            "Begrippen, voorbeelden, grenzen en bronnen om snel iets op te zoeken.",
            DocumentType.Reference,
            """
            # {{title}}

            ## Samenvatting

            ## Begrippen

            | Begrip | Betekenis |
            | --- | --- |
            |  |  |

            ## Voorbeelden

            ## Grenzen en valkuilen

            ## Bronnen
            """),
        new PageTemplate(
            "exercise",
            "Oefening",
            "Leerdoel, vereisten, opdracht, verwacht resultaat en validatie voor een oefening.",
            DocumentType.StudyNote,
            """
            # {{title}}

            ## Leerdoel

            ## Vereisten

            - [ ]

            ## Opdracht

            1.

            ## Verwacht resultaat

            ## Validatie

            - [ ]

            ## Uitwerking en reflectie

            ## Gerelateerde pagina's
            """)
    ];

    public IReadOnlyList<PageTemplate> ListTemplates() => Templates;

    public PageTemplate? FindTemplate(string key) =>
        Templates.FirstOrDefault(template => string.Equals(template.Key, key, StringComparison.OrdinalIgnoreCase));
}
