import * as React from "react"
import { cn } from "cn"
import { Label } from "@/components/ui/label"

export interface FormFieldControlProps {
  id: string
  "aria-invalid"?: boolean
  "aria-describedby"?: string
}

export interface FormFieldProps {
  id?: string
  label: React.ReactNode
  hint?: React.ReactNode
  error?: React.ReactNode
  required?: boolean
  className?: string
  children:
    | React.ReactElement<FormFieldControlProps>
    | ((controlProps: FormFieldControlProps) => React.ReactNode)
}

/**
 * Accessible field wrapper that auto-wires Label htmlFor, aria-invalid,
 * aria-describedby, helper text, and role="alert" validation error text.
 */
function FormField({
  id,
  label,
  hint,
  error,
  required = false,
  className,
  children,
}: FormFieldProps) {
  const generatedId = React.useId()
  const controlId = id ?? generatedId
  const hintId = hint ? `${controlId}-hint` : undefined
  const errorId = error ? `${controlId}-error` : undefined
  const describedBy = [hintId, errorId].filter(Boolean).join(" ") || undefined

  const controlProps: FormFieldControlProps = {
    id: controlId,
    "aria-invalid": error ? true : undefined,
    "aria-describedby": describedBy,
  }

  return (
    <div data-slot="form-field" className={cn("space-y-1.5", className)}>
      <div className="flex items-center gap-1">
        <Label htmlFor={controlId}>{label}</Label>
        {required && (
          <span className="text-xs font-semibold text-destructive" aria-hidden="true">
            *
          </span>
        )}
      </div>

      {typeof children === "function"
        ? children(controlProps)
        : React.cloneElement(children, {
            id: children.props.id ?? controlId,
            "aria-invalid": error ? true : children.props["aria-invalid"],
            "aria-describedby":
              [children.props["aria-describedby"], describedBy]
                .filter(Boolean)
                .join(" ") || undefined,
          })}

      {hint && (
        <p id={hintId} className="text-xs text-muted-foreground">
          {hint}
        </p>
      )}

      {error && (
        <p
          id={errorId}
          role="alert"
          className="text-xs font-semibold text-destructive"
        >
          {error}
        </p>
      )}
    </div>
  )
}

export { FormField }
