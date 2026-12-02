import type { LucideIcon } from 'lucide-react'
import type { ComponentProps } from 'react'
import { iconButtonClass } from './styles'

interface IconButtonProps extends Omit<ComponentProps<'button'>, 'children'> {
  /** The accessible name, e.g. "Archive “Some title”". */
  label: string
  /** Shown on hover; defaults to the label. */
  tooltip?: string
  icon: LucideIcon
}

/** A square button that shows only an icon. */
export function IconButton({
  label,
  tooltip = label,
  icon: Icon,
  className = '',
  ...button
}: IconButtonProps) {
  return (
    <button
      type="button"
      aria-label={label}
      title={tooltip}
      className={`${iconButtonClass} ${className}`}
      {...button}
    >
      <Icon aria-hidden="true" className="size-5" />
    </button>
  )
}
