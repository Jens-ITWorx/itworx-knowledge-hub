const bundledProjectLogos: Record<string, string> = {
  "blockpilot-autonomous": "/project-icons/blockpilot-autonomous.png",
  chimera: "/project-icons/chimera.png",
  devrunbook: "/project-icons/devrunbook.png",
  dockdeck: "/project-icons/dockdeck.png",
  evidencevault: "/project-icons/evidencevault.png",
  geointel: "/project-icons/geointel.png",
  gifted: "/project-icons/gifted.png",
  infrabinder: "/project-icons/infrabinder.png",
  "itworx-knowledge-hub": "/project-icons/knowledge-hub.svg",
  "itworx-mcp-hub": "/project-icons/itworx-mcp-hub.png",
  ludarium: "/project-icons/ludarium.png",
  lumaops: "/project-icons/lumaops.svg",
  mcop: "/project-icons/mcop.png",
  "microsoft-cloud-operations-platform": "/project-icons/mcop.png",
  "microsoft-cloud-operations-platform-mcop": "/project-icons/mcop.png",
  mobilityops: "/project-icons/mobilityops.svg",
  "mobilityops-fleet-ops": "/project-icons/mobilityops.svg",
  "pokemon-legacy": "/project-icons/pokemon-legacy-rom-builder.png",
  "pokemon-legacy-rom-builder": "/project-icons/pokemon-legacy-rom-builder.png",
  launchpad: "/project-icons/project-launchpad.png",
  "project-launchpad": "/project-icons/project-launchpad.png",
  projectbrain: "/project-icons/projectbrain.png",
  psforge: "/project-icons/psforge.png",
  "psforge-studio": "/project-icons/psforge.png",
  "portfolio-itworx-tech": "/project-icons/portfolio-itworx-tech.png",
  quizmonitor: "/project-icons/quizmonitor.png",
  ragcore: "/project-icons/ragcore.svg",
  spoortracker: "/project-icons/spoortracker.png",
  "unraid-appops-gateway": "/project-icons/unraid-appops-gateway.png",
  vacatureradar: "/project-icons/vacatureradar.svg",
  widefrog: "/project-icons/widefrog.png",
};

/** Resolve only same-origin attachment content or a verified bundled brand asset. */
export function projectLogoSource(
  identity: string | undefined,
  iconAttachmentId?: string | null,
): string | null {
  if (iconAttachmentId) {
    return `/api/v1/attachments/${encodeURIComponent(iconAttachmentId)}/content`;
  }

  return identity ? bundledProjectLogos[identity.toLowerCase()] ?? null : null;
}
