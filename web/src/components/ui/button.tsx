import * as React from "react"
import { type VariantProps } from "class-variance-authority"
import { cn } from "cn"
import { Slot } from "radix-ui"
import SpecularButton, { type SpecularButtonProps, type SpecularButtonSize } from "@/components/effects/SpecularButton"
import { buttonVariants } from "@/components/ui/variants"

export type ButtonEffect = "default" | "subtle" | "specular"

const SPECULAR_VARIANT_MAP: Record<
  NonNullable<VariantProps<typeof buttonVariants>["variant"]>,
  Pick<SpecularButtonProps, "tint" | "tintOpacity" | "textColor" | "lineColor" | "baseColor">
> = {
  default: {
    tint: "var(--primary)",
    tintOpacity: 0.94,
    textColor: "var(--primary-foreground)",
    lineColor: "var(--specular-rim)",
    baseColor: "var(--specular-base)",
  },
  secondary: {
    tint: "var(--secondary)",
    tintOpacity: 0.94,
    textColor: "var(--secondary-foreground)",
    lineColor: "var(--specular-rim)",
    baseColor: "var(--specular-base)",
  },
  destructive: {
    tint: "var(--destructive)",
    tintOpacity: 0.94,
    textColor: "var(--destructive-foreground)",
    lineColor: "var(--specular-rim)",
    baseColor: "var(--specular-base)",
  },
  success: {
    tint: "var(--ok-bg)",
    tintOpacity: 0.96,
    textColor: "var(--ok-ink)",
    lineColor: "var(--ok-ink)",
    baseColor: "var(--specular-base)",
  },
  outline: {
    tint: "var(--card)",
    tintOpacity: 0.88,
    textColor: "var(--foreground)",
    lineColor: "var(--primary)",
    baseColor: "var(--specular-base)",
  },
  ghost: {
    tint: "var(--well)",
    tintOpacity: 0.65,
    textColor: "var(--foreground)",
    lineColor: "var(--primary)",
    baseColor: "var(--specular-base)",
  },
  link: {
    tint: "var(--card)",
    tintOpacity: 0,
    textColor: "var(--primary)",
    lineColor: "var(--primary)",
    baseColor: "var(--specular-base)",
  },
}

const SPECULAR_SIZE_MAP: Record<NonNullable<VariantProps<typeof buttonVariants>["size"]>, SpecularButtonSize> = {
  default: "md",
  sm: "sm",
  lg: "lg",
  icon: "icon",
}

function Button({
  children,
  className,
  variant = "default",
  size = "default",
  effect = "subtle",
  specularProps,
  asChild = false,
  type,
  ...props
}: React.ComponentProps<"button"> &
  VariantProps<typeof buttonVariants> & {
    asChild?: boolean
    effect?: ButtonEffect
    specularProps?: Partial<Omit<SpecularButtonProps, "children" | "size" | "type" | "disabled" | "onClick" | "className" | "asChild">>
  }) {
  const resolvedVariant = variant ?? "default"
  const resolvedSize = size ?? "default"
  // Preserve the native <button> default inside forms (submit), while avoiding
  // an invalid `type` attribute on asChild anchors and other non-button targets.
  const childButtonProps =
    asChild && React.isValidElement<React.ComponentProps<"button">>(children) && children.type === "button"
      ? children.props
      : undefined
  const resolvedType = type ?? (asChild ? (childButtonProps ? childButtonProps.type ?? "submit" : undefined) : "submit")
  // Text-action/link variants must stay text-like; SpecularButton is strictly opt-in.
  const resolvedEffect =
    resolvedVariant === "link" && effect === "specular"
      ? "subtle"
      : effect === "default"
        ? "subtle"
        : effect

  if (resolvedEffect === "specular") {
    const themePreset = SPECULAR_VARIANT_MAP[resolvedVariant]
    return (
      <SpecularButton
        asChild={asChild}
        data-slot="button"
        data-variant={resolvedVariant}
        data-size={resolvedSize}
        data-effect="specular"
        size={SPECULAR_SIZE_MAP[resolvedSize]}
        className={className}
        {...themePreset}
        {...specularProps}
        webgl={specularProps?.webgl ?? false}
        type={resolvedType}
        {...props}
      >
        {children}
      </SpecularButton>
    )
  }

  const Comp = asChild ? Slot.Root : "button"
  const isDisabledNonButtonSlot = asChild && props.disabled && !childButtonProps

  if (isDisabledNonButtonSlot && React.isValidElement<React.HTMLAttributes<HTMLElement>>(children)) {
    const slottedChild = React.cloneElement(children, {
      onClick: (event: React.MouseEvent<HTMLElement>) => {
        event.preventDefault()
        event.stopPropagation()
      },
      "aria-disabled": true,
      tabIndex: -1,
    })

    const { disabled: _disabled, onClick: _onClick, ...slotProps } = props
    void _disabled
    void _onClick

    return (
      <Slot.Root
        data-slot="button"
        data-variant={resolvedVariant}
        data-size={resolvedSize}
        data-effect={resolvedEffect}
        className={cn(
          buttonVariants({ variant: resolvedVariant, size: resolvedSize }),
          resolvedEffect === "subtle" && "rf-specular-subtle",
          className
        )}
        aria-disabled={true}
        {...slotProps}
      >
        {slottedChild}
      </Slot.Root>
    )
  }

  return (
    <Comp
      data-slot="button"
      data-variant={resolvedVariant}
      data-size={resolvedSize}
      data-effect={resolvedEffect}
      className={cn(
        buttonVariants({ variant: resolvedVariant, size: resolvedSize }),
        resolvedEffect === "subtle" && "rf-specular-subtle",
        className
      )}
      type={resolvedType}
      {...props}
    >
      {children}
    </Comp>
  )
}

export { Button }
