import { projectArtPolygonPoints, projectArtSeed } from "./projectArtworkGeometry";
import { projectLogoSource } from "./projectLogoSource";

export function ProjectArtwork({
  identity,
  iconAttachmentId,
  className = "",
}: {
  identity: string;
  iconAttachmentId?: string | null;
  className?: string;
}) {
  const logoSource = projectLogoSource(identity, iconAttachmentId);
  const seed = projectArtSeed(identity);
  const points = projectArtPolygonPoints(identity, 36, 29, 22);
  if (logoSource) {
    return (
      <img
        className={`project-art project-logo ${className}`.trim()}
        src={logoSource}
        alt=""
        aria-hidden="true"
        data-project-logo-id={identity}
        onError={(event) => { event.currentTarget.hidden = true; }}
      />
    );
  }

  return (
    <svg
      className={`project-art ${className}`.trim()}
      viewBox="0 0 72 58"
      data-project-art-id={identity}
      data-tone={seed % 4}
      aria-hidden="true"
      focusable="false"
    >
      <path d={`M36 29 L${points.split(" ").filter((_, index) => index % 2 === 0).join(" L")}`} className="project-art-trace" />
      <polygon points={points} className="project-art-core" />
      <circle cx="36" cy="29" r={5 + (seed % 4)} className="project-art-center" />
      {points.split(" ").filter((_, index) => index % 2 === seed % 2).map((point, index) => {
        const [cx, cy] = point.split(",");
        return <circle key={index} cx={cx} cy={cy} r="1.8" className="project-art-node" />;
      })}
    </svg>
  );
}
