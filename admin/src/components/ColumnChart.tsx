import { useLayoutEffect, useRef, useState } from 'react'

export interface Column {
  /** Shown on the axis (only some, if crowded) and in the tooltip. */
  label: string
  /** Longer label for the tooltip, e.g. a full date. */
  title?: string
  value: number
}

interface Props {
  columns: Column[]
  /** Formats a value for the tooltip and the axis. */
  format?: (value: number) => string
  height?: number
  /** Accessible description of what the chart shows. */
  ariaLabel: string
}

const AXIS_WIDTH = 44
const AXIS_HEIGHT = 22
const TOP = 8
const MAX_BAR = 24
const GAP = 2

/**
 * One series of columns from a common baseline: thin bars with rounded tops, a hairline grid with
 * round ticks, and a tooltip per column (hover or keyboard focus).
 */
export function ColumnChart({ columns, format = String, height = 180, ariaLabel }: Props) {
  const box = useRef<HTMLDivElement>(null)
  const [width, setWidth] = useState(600)
  const [active, setActive] = useState<number | null>(null)

  useLayoutEffect(() => {
    const element = box.current
    if (!element) return
    const observer = new ResizeObserver(([entry]) => setWidth(Math.max(200, entry.contentRect.width)))
    observer.observe(element)
    return () => observer.disconnect()
  }, [])

  const max = Math.max(0, ...columns.map((c) => c.value))
  const ticks = niceTicks(max)
  const top = ticks[ticks.length - 1] || 1
  const plotWidth = width - AXIS_WIDTH
  const plotHeight = height - AXIS_HEIGHT - TOP
  const slot = plotWidth / Math.max(1, columns.length)
  const barWidth = Math.max(2, Math.min(MAX_BAR, slot - GAP))
  const y = (value: number) => TOP + plotHeight - (value / top) * plotHeight
  // Label every n-th column so the axis text never collides.
  const every = Math.max(1, Math.ceil(columns.length / Math.floor(plotWidth / 48)))

  const current = active !== null ? columns[active] : null

  return (
    <div className="column-chart" ref={box}>
      <svg width={width} height={height} role="img" aria-label={ariaLabel}>
        {ticks.map((t) => (
          <g key={t}>
            <line x1={AXIS_WIDTH} x2={width} y1={y(t)} y2={y(t)} className="grid" />
            <text x={AXIS_WIDTH - 8} y={y(t)} dy="0.32em" textAnchor="end" className="tick">
              {tickLabel(t, top)}
            </text>
          </g>
        ))}
        {columns.map((c, i) => {
          const x = AXIS_WIDTH + i * slot + (slot - barWidth) / 2
          const barTop = y(c.value)
          const h = TOP + plotHeight - barTop
          return (
            <g key={i}>
              {h > 0 && <path d={roundedTop(x, barTop, barWidth, h)} className={`bar ${active === i ? 'on' : ''}`} />}
              {i % every === 0 && (
                <text x={x + barWidth / 2} y={height - 6} textAnchor="middle" className="tick">
                  {c.label}
                </text>
              )}
              {/* A hit area the full height of the slot, wider than the bar. */}
              <rect
                x={AXIS_WIDTH + i * slot}
                y={TOP}
                width={slot}
                height={plotHeight}
                fill="transparent"
                tabIndex={0}
                aria-label={`${c.title ?? c.label}: ${format(c.value)}`}
                onPointerEnter={() => setActive(i)}
                onPointerLeave={() => setActive(null)}
                onFocus={() => setActive(i)}
                onBlur={() => setActive(null)}
              />
            </g>
          )
        })}
      </svg>
      {current && active !== null && (
        <div
          className="chart-tooltip"
          style={{
            left: Math.min(width - 140, Math.max(0, AXIS_WIDTH + active * slot + slot / 2 - 70)),
            top: Math.max(0, y(current.value) - 52),
          }}>
          <strong>{format(current.value)}</strong>
          <span className="muted small">{current.title ?? current.label}</span>
        </div>
      )}
    </div>
  )
}

/** A bar with 4px rounded corners at the top and a square base. */
function roundedTop(x: number, y: number, w: number, h: number) {
  const r = Math.min(4, w / 2, h)
  return `M${x},${y + h} V${y + r} Q${x},${y} ${x + r},${y} H${x + w - r} Q${x + w},${y} ${x + w},${y + r} V${y + h} Z`
}

/** 0 plus 3-5 round steps (1, 2, 2.5, 5 × 10ⁿ) that cover max. */
function niceTicks(max: number) {
  if (max <= 0) return [0, 1]
  const rough = max / 4
  const power = 10 ** Math.floor(Math.log10(rough))
  const step = [1, 2, 2.5, 5, 10].map((m) => m * power).find((s) => s >= rough) ?? 10 * power
  const ticks = []
  for (let t = 0; t < max + step; t += step) {
    ticks.push(Number(t.toFixed(6)))
    if (t >= max) break
  }
  return ticks
}

/** Plain numbers, or all compact (10K, 20K) when the axis reaches 10,000: one style per axis. */
function tickLabel(value: number, top: number) {
  if (top >= 1_000_000) return `${value / 1_000_000}M`
  if (top >= 10_000) return `${value / 1_000}K`
  return value.toLocaleString('ru-RU')
}
