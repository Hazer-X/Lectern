import type { components } from './schema'

/**
 * Shapes of the Api's requests and responses, generated from backend/openapi.json (npm run api:types), so they
 * can't drift from the server.
 */
export type Schemas = components['schemas']
