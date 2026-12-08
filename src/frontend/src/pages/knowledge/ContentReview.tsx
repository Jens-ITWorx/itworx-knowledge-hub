import { CircleAlert, CircleCheck, CircleDashed } from "lucide-react";
import { useState } from "react";
import { ApiError, apiPost, ifMatchHeader } from "../../api/client";
import type { PageDetail } from "../../api/knowledgeTypes";

const dateFormat = new Intl.DateTimeFormat("nl-BE", { dateStyle: "medium", timeStyle: "short" });

/**
 * Content review status for one page (M10 L08). This is separate from the document
 * status (Concept/Actief/…): it says which revision a person actually checked. Each
 * state has its own icon and text, so it never depends on colour alone. Editors and
 * administrators can confirm the version they are reading; the page ETag ties the
 * confirmation to exactly that version.
 */
export function ContentReview({
  page,
  canReview,
  onReviewed,
  onReload,
}: {
  page: PageDetail;
  canReview: boolean;
  onReviewed: (page: PageDetail) => void;
  onReload: () => void;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<{ message: string; stale: boolean } | null>(null);
  const review = page.review ?? null;
  const reviewer = review?.reviewedByName ?? "een onbekende gebruiker";

  async function confirm() {
    setBusy(true);
    setError(null);
    try {
      onReviewed(await apiPost<PageDetail>(`/api/v1/pages/${page.id}/review`, undefined, ifMatchHeader(page.eTag)));
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 412) {
        setError({ message: "Deze pagina is intussen gewijzigd. Laad de nieuwe versie en lees ze na voor je ze als gecontroleerd markeert.", stale: true });
      } else {
        setError({ message: caught instanceof Error ? caught.message : "Controle vastleggen is mislukt.", stale: false });
      }
    } finally {
      setBusy(false);
    }
  }

  let icon = <CircleDashed aria-hidden="true" size={16} />;
  let text = "Nog niet inhoudelijk gecontroleerd.";
  let state = "none";
  if (review?.isCurrent) {
    icon = <CircleCheck aria-hidden="true" size={16} />;
    text = `Inhoudelijk gecontroleerd door ${reviewer} op ${dateFormat.format(new Date(review.reviewedAt))} (revisie ${review.reviewedRevisionNumber}).`;
    state = "current";
  } else if (review) {
    icon = <CircleAlert aria-hidden="true" size={16} />;
    text = `Controle verouderd: revisie ${review.reviewedRevisionNumber} werd gecontroleerd door ${reviewer} op ${dateFormat.format(new Date(review.reviewedAt))}. De huidige versie is revisie ${page.currentRevisionNumber}.`;
    state = "outdated";
  }

  return (
    <section className={`content-review content-review-${state}`} aria-label="Inhoudelijke controle">
      <p className="content-review-status">{icon}<span>{text}</span></p>
      {canReview && !page.trashedAt && !review?.isCurrent && (
        <button type="button" className="button secondary" disabled={busy} onClick={() => { void confirm(); }}>
          {busy ? "Vastleggen…" : `Revisie ${page.currentRevisionNumber} als gecontroleerd markeren`}
        </button>
      )}
      {error && (
        <div className="form-error-summary" role="alert">
          {error.message}
          {error.stale && (
            <button type="button" className="secondary-action" onClick={onReload}>Nieuwe versie laden</button>
          )}
        </div>
      )}
    </section>
  );
}
