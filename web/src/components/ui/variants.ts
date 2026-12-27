import { cva } from "class-variance-authority"

export const buttonVariants = cva(
  "inline-flex shrink-0 cursor-pointer items-center justify-center gap-2 rounded-[var(--radius-control)] text-sm font-semibold whitespace-nowrap transition-[background-color,box-shadow,transform] duration-150 outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50 active:translate-y-px disabled:pointer-events-none disabled:opacity-50 aria-invalid:border-destructive [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4",
  {
    variants: {
      variant: {
        default:
          "bg-primary text-primary-foreground shadow-[0_3px_10px_-2px_var(--specular-glow)] hover:bg-primary/90",
        secondary:
          "bg-secondary text-secondary-foreground hover:bg-secondary/90",
        outline:
          "border border-input bg-card text-foreground hover:bg-well",
        ghost:
          "bg-transparent text-foreground hover:bg-well",
        destructive:
          "bg-destructive text-destructive-foreground hover:bg-destructive/90",
        success:
          "border border-ok-ink/25 bg-ok-bg text-ok-ink hover:brightness-95",
        link: "text-primary underline-offset-4 hover:underline",
      },
      size: {
        default: "min-h-10 px-4 py-2",
        sm: "min-h-9 px-3 text-xs",
        lg: "min-h-11 px-6 text-base",
        icon: "size-10",
      },
    },
    defaultVariants: {
      variant: "default",
      size: "default",
    },
  }
)

export const badgeVariants = cva(
  "inline-flex w-fit shrink-0 items-center justify-center gap-1.5 overflow-hidden rounded-[var(--radius-control)] border border-transparent px-2.5 py-0.5 text-xs font-semibold whitespace-nowrap [&>svg]:pointer-events-none [&>svg]:size-3",
  {
    variants: {
      variant: {
        default: "bg-primary text-primary-foreground",
        secondary: "bg-secondary text-secondary-foreground",
        success: "bg-ok-bg text-ok-ink border-ok-ink/25",
        warning: "bg-warn-bg text-warn-ink border-warn-ink/25",
        destructive: "bg-destructive text-destructive-foreground",
        outline: "border-input bg-card text-foreground",
        info: "border-[color:color-mix(in_srgb,var(--info-ink,_#234d6e)_22%,transparent)] bg-[var(--info-bg,#e8f0f6)] text-[var(--info-ink,#234d6e)]",
        neutral: "border-[color:color-mix(in_srgb,var(--neu-ink,_#4c3834)_20%,transparent)] bg-[var(--neu-bg,#eee8df)] text-[var(--neu-ink,#4c3834)]",
      },
    },
    defaultVariants: {
      variant: "default",
    },
  }
)
