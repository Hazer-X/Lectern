import { ALargeSmall } from 'lucide-react'
import { useId, useRef } from 'react'
import { ErrorAlert } from '../../components/ErrorAlert'
import { IconButton } from '../../components/IconButton'
import { useKeyboardShortcuts } from '../../components/useKeyboardShortcuts'
import {
  readerLimits,
  useChangeSettings,
  useReaderSettings,
  type ReaderFont,
  type ReaderTheme,
} from '../settings/api'

const themeOptions: { value: ReaderTheme; label: string }[] = [
  { value: 'System', label: 'Same as device' },
  { value: 'Light', label: 'Light' },
  { value: 'Dark', label: 'Dark' },
  { value: 'Sepia', label: 'Sepia' },
]

const fontOptions: { value: ReaderFont; label: string }[] = [
  { value: 'Serif', label: 'Serif' },
  { value: 'Sans', label: 'Sans-serif' },
  { value: 'Mono', label: 'Monospace' },
]

interface ReaderSettingsPanelProps {
  open: boolean
  onOpenChange: (open: boolean) => void
}

/**
 * An "Aa" button that shows the reader's theme and text settings in a panel below it (a disclosure, not a modal, so
 * the article stays usable while it is open). Changes apply as they are made. Esc closes the panel and puts focus
 * back on the button.
 */
export function ReaderSettingsPanel({ open, onOpenChange }: ReaderSettingsPanelProps) {
  const panelId = useId()
  const button = useRef<HTMLButtonElement>(null)
  useKeyboardShortcuts(
    open
      ? {
          Escape: () => {
            onOpenChange(false)
            button.current?.focus()
          },
        }
      : {},
  )

  return (
    <div className="relative">
      <IconButton
        ref={button}
        onClick={() => onOpenChange(!open)}
        aria-expanded={open}
        aria-controls={panelId}
        icon={ALargeSmall}
        label="Reader settings"
      />
      {open && (
        <section
          id={panelId}
          aria-label="Reader settings"
          className="absolute top-full right-0 z-20 mt-2 flex w-80 max-w-[calc(100vw-2rem)] flex-col gap-4 rounded-lg border border-line bg-page p-4 shadow-lg"
        >
          <SettingsForm />
        </section>
      )}
    </div>
  )
}

/** Its own component, so a pending save is sent when the panel closes (the hook flushes on unmount). */
function SettingsForm() {
  const settings = useReaderSettings()
  const { change, problem } = useChangeSettings()

  // Every save sends all the settings, so nothing can be changed before the saved ones are known.
  if (settings.isPending) return <output>Loading your settings…</output>
  if (settings.isError) return <ErrorAlert error={settings.error} />

  const current = settings.data
  return (
    <>
      <Choice
        legend="Theme"
        options={themeOptions}
        selected={current.theme}
        onSelect={(theme) => change({ theme })}
      />
      <Choice
        legend="Font"
        options={fontOptions}
        selected={current.fontFamily}
        onSelect={(fontFamily) => change({ fontFamily })}
      />
      <Slider
        label="Text size"
        value={current.fontSize}
        limits={readerLimits.fontSize}
        step={1}
        unit="pixels"
        onChange={(fontSize) => change({ fontSize })}
      />
      <Slider
        label="Line width"
        value={current.lineWidth}
        limits={readerLimits.lineWidth}
        step={5}
        unit="characters"
        onChange={(lineWidth) => change({ lineWidth })}
      />
      {problem !== null && <ErrorAlert error={problem} />}
    </>
  )
}

interface ChoiceProps<T extends string> {
  legend: string
  options: { value: T; label: string }[]
  selected: T
  onSelect: (value: T) => void
}

function Choice<T extends string>({ legend, options, selected, onSelect }: ChoiceProps<T>) {
  const name = useId()
  return (
    <fieldset>
      <legend className="font-medium">{legend}</legend>
      <div className="mt-1 flex flex-wrap gap-x-4 gap-y-1">
        {options.map((option) => (
          <label key={option.value} className="flex items-center gap-2">
            <input
              type="radio"
              name={name}
              value={option.value}
              checked={option.value === selected}
              onChange={() => onSelect(option.value)}
              className="size-4 accent-ink"
            />
            {option.label}
          </label>
        ))}
      </div>
    </fieldset>
  )
}

interface SliderProps {
  label: string
  value: number
  limits: { min: number; max: number }
  step: number
  unit: string
  onChange: (value: number) => void
}

function Slider({ label, value, limits, step, unit, onChange }: SliderProps) {
  const id = useId()
  const valueText = `${value} ${unit}`
  return (
    <div className="flex flex-col gap-1">
      <div className="flex justify-between">
        <label htmlFor={id} className="font-medium">
          {label}
        </label>
        {/* Screen readers hear aria-valuetext instead. */}
        <span aria-hidden="true" className="text-muted">
          {valueText}
        </span>
      </div>
      <input
        id={id}
        type="range"
        min={limits.min}
        max={limits.max}
        step={step}
        value={value}
        aria-valuetext={valueText}
        onChange={(event) => onChange(Number(event.target.value))}
        className="accent-ink"
      />
    </div>
  )
}
