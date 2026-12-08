import { Check, Loader2, X } from "lucide-react";
import { useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import { apiGet } from "../api/client";

export type WorkspaceMember = { id: string; displayName: string; email: string };
type WorkspaceMemberListResponse = { items: WorkspaceMember[] };

type OwnerPickerProps = {
  /** Form field name the selected owner's ID is submitted under (the existing
   * FormData-based submit handlers in ServiceDetailPage.tsx / project dialogs keep
   * working unchanged via the hidden input this component renders). */
  name: string;
  /** The currently-set owner's ID, if any — resolved to a human-readable label on
   * mount so the field never shows a raw GUID. */
  defaultValue?: string | null | undefined;
  disabled?: boolean;
  "aria-label"?: string;
};

/**
 * Accessible, searchable workspace-member picker
 * (docs/adr/ADR-029-v2-r5-final-hardening.md, brief Phase 7) — replaces manual
 * `OwnerId`/GUID entry. Searches `GET /api/v1/workspace/members` (name or email),
 * scoped server-side to the current workspace's enabled members only. Fully keyboard
 * operable (ARIA combobox pattern: ArrowUp/ArrowDown/Enter/Escape), with loading,
 * empty, clear and disabled states.
 */
export function OwnerPicker({ name, defaultValue, disabled, ...ariaProps }: OwnerPickerProps) {
  const listboxId = useId();
  const [selectedId, setSelectedId] = useState<string | null>(defaultValue ?? null);
  const [selectedLabel, setSelectedLabel] = useState<string | null>(null);
  const [query, setQuery] = useState("");
  const [open, setOpen] = useState(false);
  const [members, setMembers] = useState<WorkspaceMember[] | null>(null);
  const [loading, setLoading] = useState(false);
  const [activeIndex, setActiveIndex] = useState(-1);
  const containerRef = useRef<HTMLDivElement>(null);

  // Resolve an already-set owner's ID to a human-readable label — never show the raw
  // GUID. Falls back to showing the ID itself only if the member can't be resolved
  // (e.g. since disabled/removed from the workspace) rather than showing nothing.
  useEffect(() => {
    if (!defaultValue) {
      return;
    }
    let cancelled = false;
    apiGet<WorkspaceMemberListResponse>("/api/v1/workspace/members")
      .then((response) => {
        if (cancelled) return;
        const match = response.items.find((item) => item.id === defaultValue);
        setSelectedLabel(match ? `${match.displayName} (${match.email})` : defaultValue);
      })
      .catch(() => {
        if (!cancelled) setSelectedLabel(defaultValue);
      });
    return () => {
      cancelled = true;
    };
  }, [defaultValue]);

  useEffect(() => {
    if (!open) return;
    let cancelled = false;
    const timeout = window.setTimeout(() => {
      setLoading(true);
      apiGet<WorkspaceMemberListResponse>(`/api/v1/workspace/members?q=${encodeURIComponent(query.trim())}`)
        .then((response) => {
          if (cancelled) return;
          setMembers(response.items);
          setActiveIndex(response.items.length > 0 ? 0 : -1);
        })
        .catch(() => {
          if (!cancelled) setMembers([]);
        })
        .finally(() => {
          if (!cancelled) setLoading(false);
        });
    }, 250);
    return () => {
      cancelled = true;
      window.clearTimeout(timeout);
    };
  }, [open, query]);

  useEffect(() => {
    function onPointerDown(event: MouseEvent) {
      if (containerRef.current && !containerRef.current.contains(event.target as Node)) {
        setOpen(false);
      }
    }
    document.addEventListener("mousedown", onPointerDown);
    return () => document.removeEventListener("mousedown", onPointerDown);
  }, []);

  function select(member: WorkspaceMember) {
    setSelectedId(member.id);
    setSelectedLabel(`${member.displayName} (${member.email})`);
    setOpen(false);
    setQuery("");
  }

  function clear() {
    setSelectedId(null);
    setSelectedLabel(null);
    setQuery("");
  }

  function onKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (disabled) return;
    if (!open) {
      if (event.key === "ArrowDown" || event.key === "Enter") {
        event.preventDefault();
        setOpen(true);
      }
      return;
    }
    if (event.key === "ArrowDown") {
      event.preventDefault();
      setActiveIndex((current) => Math.min(current + 1, (members?.length ?? 1) - 1));
    } else if (event.key === "ArrowUp") {
      event.preventDefault();
      setActiveIndex((current) => Math.max(current - 1, 0));
    } else if (event.key === "Enter") {
      event.preventDefault();
      const active = members && activeIndex >= 0 ? members[activeIndex] : undefined;
      if (active) select(active);
    } else if (event.key === "Escape") {
      event.preventDefault();
      setOpen(false);
    }
  }

  return (
    <div className="owner-picker" ref={containerRef}>
      <div className="owner-picker-control">
        <input
          id={`${listboxId}-input`}
          type="text"
          role="combobox"
          aria-expanded={open}
          aria-controls={listboxId}
          aria-autocomplete="list"
          aria-activedescendant={open && activeIndex >= 0 ? `${listboxId}-option-${activeIndex}` : undefined}
          aria-label={ariaProps["aria-label"]}
          disabled={disabled}
          value={open ? query : (selectedLabel ?? "")}
          placeholder="Zoek op naam of e-mail…"
          autoComplete="off"
          onFocus={() => {
            setOpen(true);
            setQuery("");
          }}
          onChange={(event) => setQuery(event.target.value)}
          onKeyDown={onKeyDown}
        />
        {loading && open && <Loader2 aria-hidden="true" size={14} className="owner-picker-spinner" />}
        {selectedId && !open && (
          <button
            type="button"
            className="icon-button"
            aria-label="Eigenaar wissen"
            disabled={disabled}
            onClick={clear}
          >
            <X aria-hidden="true" size={14} />
          </button>
        )}
      </div>
      {open && (
        <ul id={listboxId} role="listbox" aria-label="Gebruikers" className="owner-picker-listbox">
          {!loading && members && members.length === 0 && (
            <li className="owner-picker-empty" role="status">Geen gebruikers gevonden.</li>
          )}
          {members?.map((member, index) => (
            <li
              key={member.id}
              id={`${listboxId}-option-${index}`}
              role="option"
              aria-selected={index === activeIndex}
              className={index === activeIndex ? "active" : undefined}
              // onMouseDown (not onClick) fires before the input's onBlur/outside-click
              // handler would otherwise close the list first.
              onMouseDown={(event) => {
                event.preventDefault();
                select(member);
              }}
            >
              <span>
                <strong>{member.displayName}</strong>
                <small>{member.email}</small>
              </span>
              {member.id === selectedId && <Check aria-hidden="true" size={14} />}
            </li>
          ))}
        </ul>
      )}
      <input type="hidden" name={name} value={selectedId ?? ""} />
    </div>
  );
}
