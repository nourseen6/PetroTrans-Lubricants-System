type PrintMessage = { type: 'print' | 'pdf'; fileName?: string }

function host(): { postMessage: (msg: unknown) => void } | undefined {
  const chrome = (window as unknown as { chrome?: { webview?: { postMessage: (msg: unknown) => void } } }).chrome
  return chrome?.webview
}

export function requestPrint(title?: string) {
  if (title) document.title = title
  fitToOnePage()
  const bridge = host()
  if (bridge) {
    const message: PrintMessage = { type: 'print' }
    bridge.postMessage(message)
    return
  }
  window.print()
}

export function requestPdf(fileName: string) {
  fitToOnePage()
  const bridge = host()
  if (bridge) {
    const message: PrintMessage = { type: 'pdf', fileName }
    bridge.postMessage(message)
    return
  }
  window.print()
}

// A4 minus the @page margins in index.css (14mm top, 18mm bottom, 12mm sides), in CSS pixels.
const MM = 96 / 25.4
const PAGE_WIDTH = (210 - 24) * MM
const PAGE_HEIGHT = (297 - 32) * MM
// Below this the text would be too small to read, so a very long document keeps its normal pages.
const MIN_SCALE = 0.5
// Print styles differ slightly from screen styles, so leave a little room.
const SAFETY = 0.94

/**
 * Shrinks the sheet so the whole document prints on one page. It measures the sheet at the print
 * width, then stores the result in CSS variables that only the print styles use, so the screen is unchanged.
 */
export function fitToOnePage() {
  const sheet = document.querySelector<HTMLElement>('.print-sheet')
  if (!sheet) return
  const style = sheet.style
  for (const name of ['--print-zoom', '--print-width', '--print-min']) style.removeProperty(name)

  const hidden = Array.from(sheet.querySelectorAll<HTMLElement>('.print-actions'))
  const saved = { width: style.width, minHeight: style.minHeight, padding: style.padding, maxWidth: style.maxWidth, margin: style.margin }
  hidden.forEach((el) => el.style.setProperty('display', 'none'))
  style.minHeight = '0'
  style.padding = '0'
  style.maxWidth = 'none'
  style.margin = '0'

  let scale = 1
  try {
    // Narrower text wraps more and a wider layout wraps less, so repeat until the scale settles.
    for (let i = 0; i < 5; i += 1) {
      style.width = `${PAGE_WIDTH / scale}px`
      const height = sheet.scrollHeight
      const next = Math.min(1, PAGE_HEIGHT / Math.max(height, 1))
      if (Math.abs(next - scale) < 0.005) {
        scale = next
        break
      }
      scale = next
    }
  } finally {
    hidden.forEach((el) => el.style.removeProperty('display'))
    style.width = saved.width
    style.minHeight = saved.minHeight
    style.padding = saved.padding
    style.maxWidth = saved.maxWidth
    style.margin = saved.margin
  }

  if (scale >= 1 || scale * SAFETY < MIN_SCALE) return
  const fitted = scale * SAFETY
  style.setProperty('--print-zoom', fitted.toFixed(4))
  style.setProperty('--print-width', `${(PAGE_WIDTH / fitted).toFixed(1)}px`)
  style.setProperty('--print-min', '0px')
}

// Ctrl+P and the desktop print dialog also go through here.
window.addEventListener('beforeprint', fitToOnePage)
