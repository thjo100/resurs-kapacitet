// Enkel fetch-wrapper mot .NET-API:t. Kakbaserad inloggning (same-origin).
export class ApiError extends Error {
  constructor(message, status, body) {
    super(message)
    this.status = status
    this.body = body
  }
}

async function request(method, url, body, raw = false) {
  // Demoläge (npm run build:demo): svaren kommer från en webbläsarbaserad backend.
  if (import.meta.env.VITE_DEMO === 'true') {
    const { mockRequest } = await import('./demo/mockApi.js')
    return mockRequest(method, url, body)
  }
  const opts = { method, headers: {}, credentials: 'same-origin' }
  if (body instanceof Blob) {
    // Filer (t.ex. profilbild) skickas som de är.
    opts.headers['Content-Type'] = body.type || 'application/octet-stream'
    opts.body = body
  } else if (body !== undefined) {
    opts.headers['Content-Type'] = 'application/json'
    opts.body = raw ? body : JSON.stringify(body)
  }
  let res
  try {
    res = await fetch(url, opts)
  } catch {
    throw new ApiError('Kunde inte nå servern. Kontrollera nätverket.', 0)
  }
  if (res.status === 204) return null
  const isJson = res.headers.get('content-type')?.includes('json')
  const data = isJson ? await res.json().catch(() => null) : await res.text()
  if (!res.ok) {
    const message =
      (data && typeof data === 'object' && (data.detail || data.title)) ||
      {
        401: 'Du behöver logga in.',
        403: 'Du saknar behörighet för detta.',
        404: 'Hittades inte.',
        409: 'Konflikt med befintlig data.',
        413: 'Filen är för stor.',
        415: 'Filtypen stöds inte.',
        429: 'För många försök. Vänta en stund.',
      }[res.status] ||
      `Något gick fel (${res.status}).`
    throw new ApiError(message, res.status, data)
  }
  return data
}

export const api = {
  get: (url) => request('GET', url),
  post: (url, body) => request('POST', url, body ?? {}),
  // Skickar text som den är (t.ex. JSON med kommentarer som servern själv tolkar).
  postText: (url, text) => request('POST', url, text, true),
  put: (url, body) => request('PUT', url, body ?? {}),
  // Skickar en fil (Blob) som anropets kropp.
  putFile: (url, blob) => request('PUT', url, blob),
  del: (url) => request('DELETE', url),
}

// Demoläget har ingen server som kan visa bilder – där slås bilden upp i demodatan.
let demoPhoto = null
export const setDemoPhotoLookup = (fn) => (demoPhoto = fn)

/** Adress till en persons profilbild, eller null om personen saknar bild. */
export function photoSrc(id, version) {
  if (!id || !version) return null
  if (import.meta.env.VITE_DEMO === 'true') return demoPhoto?.(id) ?? null
  return `/api/people/${id}/photo?v=${version}`
}
