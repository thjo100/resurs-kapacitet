// Profilbilder förminskas i webbläsaren innan de skickas: kvadratisk mittbeskärning, JPEG.
// Då blir bilden liten (ofta under 60 kB) även om originalet är ett stort foto från mobilen.
export const MAX_PHOTO_BYTES = 2 * 1024 * 1024
export const PHOTO_TYPES = ['image/jpeg', 'image/png', 'image/webp']

export async function squarePhoto(file, size = 400) {
  if (!PHOTO_TYPES.includes(file.type)) throw new Error('Bilden måste vara JPG, PNG eller WebP.')
  if (file.size > 20 * 1024 * 1024) throw new Error('Bilden är för stor.')
  const bitmap = await loadImage(file)
  const side = Math.min(bitmap.width, bitmap.height)
  const out = Math.min(size, side)
  const canvas = document.createElement('canvas')
  canvas.width = out
  canvas.height = out
  const ctx = canvas.getContext('2d')
  ctx.imageSmoothingQuality = 'high'
  ctx.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, out, out)
  bitmap.close?.()
  const blob = await new Promise((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.86))
  if (!blob) throw new Error('Kunde inte läsa bilden.')
  if (blob.size > MAX_PHOTO_BYTES) throw new Error('Bilden är för stor (högst 2 MB).')
  return blob
}

async function loadImage(file) {
  if ('createImageBitmap' in window) {
    try {
      return await createImageBitmap(file, { imageOrientation: 'from-image' })
    } catch {
      /* faller tillbaka på <img> */
    }
  }
  const url = URL.createObjectURL(file)
  try {
    const img = new Image()
    img.src = url
    await img.decode()
    return img
  } catch {
    throw new Error('Kunde inte läsa bilden.')
  } finally {
    URL.revokeObjectURL(url)
  }
}
