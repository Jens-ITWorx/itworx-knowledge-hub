import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { App } from "./App";
import { installSkipLinkFocusHandler } from "./accessibility/skip-link-focus";
// Order is the cascade. Tokens and base resets first, then the component vocabulary,
// then progressively more specific surfaces, and finally the responsive overrides, which
// must stay last so their breakpoints can win against everything above.
import "./design-system/tokens.css";
import "./design-system/base.css";
import "./design-system/components.css";
import "./design-system/shell.css";
import "./design-system/workspaces.css";
import "./design-system/editor.css";
import "./design-system/documents.css";
import "./design-system/forms.css";
import "./design-system/auth.css";
import "./design-system/responsive.css";

// Keep the document-level skip link available on pre-authentication screens too.
const removeSkipLinkFocusHandler = installSkipLinkFocusHandler();
if (import.meta.hot) {
  import.meta.hot.dispose(removeSkipLinkFocusHandler);
}

const root = document.getElementById("root");
if (!root) {
  throw new Error("The root element is missing.");
}

createRoot(root).render(
  <StrictMode>
    <App />
  </StrictMode>
);
