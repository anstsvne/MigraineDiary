<script setup lang="ts">
import { computed } from 'vue'

type ChartUnit = 'count' | 'intensity' | 'duration'

interface ChartPoint {
  label: string
  value: number | null
}

interface ChartCoordinate extends ChartPoint {
  index: number
  x: number
  y: number
}

const props = defineProps<{
  title: string
  description: string
  unit: ChartUnit
  points: ChartPoint[]
  emptyMessage?: string
}>()

const viewWidth = 720
const viewHeight = 270
const padding = { top: 18, right: 18, bottom: 48, left: 58 }
const plotWidth = viewWidth - padding.left - padding.right
const plotHeight = viewHeight - padding.top - padding.bottom
const plotBottom = padding.top + plotHeight

const validValues = computed(() =>
  props.points.flatMap((point) =>
    point.value !== null && Number.isFinite(point.value) ? [Math.max(0, point.value)] : [],
  ),
)

const hasData = computed(() => validValues.value.length > 0)

const maxValue = computed(() => {
  const maximum = Math.max(0, ...validValues.value)
  return maximum > 0 ? maximum : 1
})

const coordinates = computed<ChartCoordinate[]>(() =>
  props.points.map((point, index) => {
    const x =
      props.points.length <= 1
        ? padding.left + plotWidth / 2
        : padding.left + (index / (props.points.length - 1)) * plotWidth

    const value =
      point.value !== null && Number.isFinite(point.value) ? Math.max(0, point.value) : null

    const y =
      value === null ? plotBottom : padding.top + plotHeight - (value / maxValue.value) * plotHeight

    return {
      index,
      label: point.label,
      value,
      x,
      y,
    }
  }),
)

const linePaths = computed(() => {
  const paths: string[] = []
  let commands: string[] = []

  const finishSegment = () => {
    if (commands.length > 1) {
      paths.push(commands.join(' '))
    }
    commands = []
  }

  for (const point of coordinates.value) {
    if (point.value === null) {
      finishSegment()
      continue
    }

    commands.push(`${commands.length === 0 ? 'M' : 'L'} ${point.x.toFixed(2)} ${point.y.toFixed(2)}`)
  }

  finishSegment()
  return paths
})

const markers = computed(() =>
  coordinates.value.filter(
    (point): point is ChartCoordinate & { value: number } => point.value !== null,
  ),
)

const gridLines = computed(() =>
  [0, 0.5, 1].map((ratio) => ({
    y: padding.top + ratio * plotHeight,
    value: maxValue.value * (1 - ratio),
  })),
)

const xLabels = computed(() => {
  const pointCount = props.points.length
  if (pointCount === 0) return []

  const labelCount = Math.min(5, pointCount)
  const indexes = Array.from({ length: labelCount }, (_, index) =>
    labelCount === 1 ? 0 : Math.round((index * (pointCount - 1)) / (labelCount - 1)),
  )

  return [...new Set(indexes)].flatMap((index) => {
    const point = coordinates.value[index]
    return point ? [{ index, x: point.x, label: point.label }] : []
  })
})

function formatDuration(minutes: number): string {
  const rounded = Math.max(0, Math.round(minutes))
  const hours = Math.floor(rounded / 60)
  const remainingMinutes = rounded % 60

  if (hours === 0) return `${rounded} мин`
  return remainingMinutes ? `${hours} ч ${remainingMinutes} мин` : `${hours} ч`
}

function formatValue(value: number): string {
  switch (props.unit) {
    case 'count':
      return String(Math.round(value))
    case 'intensity':
      return value.toFixed(1)
    case 'duration':
      return formatDuration(value)
  }
}

function formatPointValue(value: number): string {
  return props.unit === 'intensity' ? `${value.toFixed(1)}/10` : formatValue(value)
}
</script>

<template>
  <article class="statistics-chart">
    <header class="chart-heading">
      <h3>{{ title }}</h3>
      <p>{{ description }}</p>
    </header>

    <p v-if="!hasData" class="chart-empty">
      {{ emptyMessage ?? 'За выбранный период недостаточно данных для графика.' }}
    </p>

    <svg
      v-else
      class="chart-svg"
      :viewBox="`0 0 ${viewWidth} ${viewHeight}`"
      role="img"
      :aria-label="`${title}. ${description}`"
    >
      <g v-for="line in gridLines" :key="line.y">
        <line
          class="chart-grid-line"
          :x1="padding.left"
          :x2="viewWidth - padding.right"
          :y1="line.y"
          :y2="line.y"
        />
        <text class="chart-axis-label" :x="padding.left - 10" :y="line.y + 4">
          {{ formatValue(line.value) }}
        </text>
      </g>

      <path
        v-for="(path, index) in linePaths"
        :key="index"
        class="chart-line"
        :d="path"
      />

      <g v-for="point in markers" :key="point.index">
        <circle class="chart-point" :cx="point.x" :cy="point.y" r="4.5">
          <title>{{ point.label }}: {{ formatPointValue(point.value) }}</title>
        </circle>
      </g>

      <g v-for="label in xLabels" :key="label.index">
        <text class="chart-x-label" :x="label.x" :y="viewHeight - 14">
          {{ label.label }}
        </text>
      </g>
    </svg>

    <p v-if="hasData" class="chart-footnote">
      Максимальное значение: {{ formatPointValue(maxValue) }}
    </p>
  </article>
</template>

<style scoped>
.statistics-chart {
  min-width: 0;
  padding: 20px;
  border: 1px solid var(--md-border);
  border-radius: 20px;
  background: var(--md-card);
  box-shadow: 0 5px 20px #4b2c7010;
}

.chart-heading {
  margin-bottom: 12px;
}

.chart-heading h3 {
  margin: 0 0 6px;
  color: var(--md-dark);
  font-size: 16px;
  letter-spacing: -0.25px;
}

.chart-heading p,
.chart-footnote {
  margin: 0;
  color: var(--md-muted);
  font-size: 12px;
  line-height: 1.5;
}

.chart-svg {
  display: block;
  width: 100%;
  height: auto;
  overflow: visible;
}

.chart-grid-line {
  stroke: var(--md-border);
  stroke-width: 1;
  stroke-dasharray: 4 5;
}

.chart-axis-label,
.chart-x-label {
  fill: var(--md-muted);
  font-size: 11px;
}

.chart-axis-label {
  text-anchor: end;
}

.chart-x-label {
  text-anchor: middle;
}

.chart-line {
  fill: none;
  stroke: var(--md-primary);
  stroke-width: 3;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.chart-point {
  fill: var(--md-primary);
  stroke: var(--md-card);
  stroke-width: 2.5;
}

.chart-empty {
  margin: 0;
  padding: 34px 12px;
  border-radius: 14px;
  background: var(--md-soft);
  color: var(--md-muted);
  font-size: 13px;
  text-align: center;
}

.chart-footnote {
  margin-top: 6px;
}

@media (max-width: 520px) {
  .statistics-chart {
    padding: 16px;
  }
}
</style>
