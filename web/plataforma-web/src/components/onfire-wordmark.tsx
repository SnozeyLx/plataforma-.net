import { useId } from "react";

export function OnFireWordmark({ size = "md" }: { size?: "sm" | "md" | "lg" }) {
  const gradId = `onfire-logo-f-${useId().replace(/:/g, "")}`;
  const textClass =
    size === "lg" ? "text-2xl" : size === "sm" ? "text-base" : "text-xl";

  return (
    <span
      aria-label="ONFIRE"
      className={`font-display inline-flex items-baseline font-extrabold tracking-tight text-[#F8FAFC] ${textClass}`}
    >
      <span>ON</span>
      <svg
        viewBox="0 0 32 40"
        fill="none"
        aria-hidden="true"
        className="relative top-[0.025em] ml-[0.14em] mr-[-0.04em] shrink-0 drop-shadow-[0_0_8px_rgba(249,115,22,0.35)]"
        style={{ height: "0.81em", width: "auto" }}
      >
        <defs>
          <linearGradient
            id={gradId}
            x1="-4"
            y1="-7"
            x2="28"
            y2="43"
            gradientUnits="userSpaceOnUse"
          >
            <stop offset="0%" stopColor="#FDE047" />
            <stop offset="45%" stopColor="#F97316" />
            <stop offset="100%" stopColor="#EA580C" />
          </linearGradient>
        </defs>
        <path
          d="M0 0 H32 L28 9 H11 V16 H25 L22 25 H11 V40 H0 V0 Z"
          fill={`url(#${gradId})`}
        />
      </svg>
      <span>IRE</span>
    </span>
  );
}
