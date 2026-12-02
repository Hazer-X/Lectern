import { ImportSection } from '../imports/ImportSection'
import { ExportSection } from './ExportSection'

export function SettingsPage() {
  return (
    <>
      <h1 className="text-2xl font-semibold">Settings</h1>
      <ImportSection />
      <ExportSection />
    </>
  )
}
