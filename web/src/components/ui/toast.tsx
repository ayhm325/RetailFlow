import * as React from "react"
import { cva, type VariantProps } from "class-variance-authority"
import { cn } from "cn"
import { XIcon } from "lucide-react"
import { Toast as ToastPrimitive } from "radix-ui"

function getDefaultCloseLabel(): string {
  if (typeof document !== "undefined" && document.documentElement.lang?.toLowerCase().startsWith("ar")) {
    return "إغلاق الإشعار"
  }
  return "Dismiss notification"
}

const ToastProvider = ToastPrimitive.Provider

function ToastViewport({
  className,
  ...props
}: React.ComponentProps<typeof ToastPrimitive.Viewport>) {
  return (
    <ToastPrimitive.Viewport
      data-slot="toast-viewport"
      className={cn(
        "fixed bottom-0 end-0 z-[100] flex max-h-screen w-full max-w-sm flex-col gap-2 p-4 outline-none",
        className
      )}
      {...props}
    />
  )
}

const toastVariants = cva(
  "group pointer-events-auto relative flex w-full items-start justify-between gap-3 overflow-hidden rounded-[var(--radius-card)] border p-4 text-start shadow-[var(--shadow-raised)] transition-all data-[swipe=cancel]:translate-x-0 data-[swipe=end]:translate-x-[var(--radix-toast-swipe-end-x)] data-[swipe=move]:translate-x-[var(--radix-toast-swipe-move-x)] data-[swipe=move]:transition-none data-[state=closed]:animate-out data-[state=closed]:fade-out-80 data-[state=open]:animate-in data-[state=open]:fade-in-0",
  {
    variants: {
      variant: {
        default: "border-border bg-card text-card-foreground",
        success: "border-ok-ink/30 bg-ok-bg text-ok-ink",
        warning: "border-warn-ink/35 bg-warn-bg text-warn-ink",
        destructive: "border-destructive/40 bg-destructive text-destructive-foreground",
      },
    },
    defaultVariants: {
      variant: "default",
    },
  }
)

function Toast({
  className,
  variant = "default",
  type,
  ...props
}: React.ComponentProps<typeof ToastPrimitive.Root> &
  VariantProps<typeof toastVariants>) {
  const resolvedType =
    type ?? (variant === "destructive" ? "foreground" : "background")

  return (
    <ToastPrimitive.Root
      data-slot="toast"
      data-variant={variant}
      type={resolvedType}
      className={cn(toastVariants({ variant }), className)}
      {...props}
    />
  )
}

function ToastTitle({
  className,
  ...props
}: React.ComponentProps<typeof ToastPrimitive.Title>) {
  return (
    <ToastPrimitive.Title
      data-slot="toast-title"
      className={cn("text-sm font-semibold leading-snug", className)}
      {...props}
    />
  )
}

function ToastDescription({
  className,
  ...props
}: React.ComponentProps<typeof ToastPrimitive.Description>) {
  return (
    <ToastPrimitive.Description
      data-slot="toast-description"
      className={cn("text-xs opacity-90", className)}
      {...props}
    />
  )
}

function ToastAction({
  className,
  ...props
}: React.ComponentProps<typeof ToastPrimitive.Action>) {
  return (
    <ToastPrimitive.Action
      data-slot="toast-action"
      className={cn(
        "inline-flex shrink-0 cursor-pointer items-center justify-center rounded-[var(--radius-control)] border border-current/25 bg-transparent px-2.5 py-1 text-xs font-semibold transition-colors hover:bg-current/10 focus-visible:outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:pointer-events-none disabled:opacity-50",
        className
      )}
      {...props}
    />
  )
}

function ToastClose({
  className,
  closeLabel,
  ...props
}: React.ComponentProps<typeof ToastPrimitive.Close> & {
  closeLabel?: string
}) {
  return (
    <ToastPrimitive.Close
      data-slot="toast-close"
      aria-label={closeLabel ?? getDefaultCloseLabel()}
      className={cn(
        "inline-flex size-7 shrink-0 cursor-pointer items-center justify-center rounded-[var(--radius-control)] opacity-75 transition-opacity hover:opacity-100 focus-visible:outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50",
        className
      )}
      {...props}
    >
      <XIcon className="size-4" aria-hidden="true" />
    </ToastPrimitive.Close>
  )
}

export {
  Toast,
  ToastAction,
  ToastClose,
  ToastDescription,
  ToastProvider,
  ToastTitle,
  ToastViewport,
}
