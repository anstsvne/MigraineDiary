<script setup lang="ts">
import { computed } from 'vue'

interface TrendPoint {
  time: number
  label: string
  value: number
}
interface TrendSeries {
  label: string
  color: string
  points: TrendPoint[]
}
const props = defineProps<{
  title: string
  description: string
  unit: string
  series: TrendSeries[]
  domain: { from: number; to: number }
  highlights: { from: number; to: number }[]
}>()

const width = 800
const height = 285
const left = 54
const right = 26
const top = 18
const bottom = 48
const plotWidth = width - left - right
const plotHeight = height - top - bottom
const points = computed(() => props.series.flatMap((series) => series.points))
const bounds = computed(() => {
  const first = props.domain.from
  const last = props.domain.to
  let max = 0
  for (const point of points.value) {
    max = Math.max(max, point.value)
  }
  return { first, last, max: Math.max(20, Math.ceil(max / 20) * 20) }
})
function x(time: number): number {
  const { first, last } = bounds.value
  return first === last ? left + plotWidth / 2 : left + ((time - first) / (last - first)) * plotWidth
}
function y(value: number): number {
  return top + plotHeight * (1 - value / bounds.value.max)
}
const grid = computed(() => Array.from({ length: 5 }, (_, i) => bounds.value.max * i / 4))
const lines = computed(() => props.series.map((series) => ({
  ...series,
  coordinates: series.points.map((point) => ({ ...point, x: x(point.time), y: y(point.value) })),
  path: series.points.map((point, i) => `${i === 0 ? 'M' : 'L'} ${x(point.time)} ${y(point.value)}`).join(' '),
})))
const labels = computed(() => {
  if (!points.value.length) return []
  const { first, last } = bounds.value
  const times = first === last ? [first] : Array.from({ length: 5 }, (_, i) => first + (last - first) * i / 4)
  const shortRange = last - first < 86400000 * 2
  const formatter = new Intl.DateTimeFormat('ru-RU', shortRange
    ? { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }
    : { day: '2-digit', month: '2-digit', year: '2-digit' })
  return times.map((time) => ({ time, x: x(time), label: formatter.format(new Date(time === last ? time - 1 : time)) }))
})
const formatValue = (value: number) => new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 1 }).format(value)
</script>

<template>
  <article class="trend-card">
    <h3>{{ title }}</h3>
    <p>{{ description }} · {{ unit }}</p>
    <p v-if="!points.length" class="empty">Нет измерений для построения графика.</p>
    <template v-else>
      <div class="chart-scroll">
        <svg :viewBox="`0 0 ${width} ${height}`" role="img" :aria-label="`${title}, ${unit}`">
          <rect v-for="band in highlights" :key="band.from" :x="x(band.from)" :y="top" :width="Math.max(0, x(band.to) - x(band.from))" :height="plotHeight" fill="#d5b9ef" opacity="0.45" />
          <g v-for="tick in grid" :key="tick">
            <line :x1="left" :x2="width - right" :y1="y(tick)" :y2="y(tick)" class="grid-line" />
            <text :x="left - 8" :y="y(tick) + 4" text-anchor="end">{{ formatValue(tick) }}</text>
          </g>
          <g v-for="seriesLine in lines" :key="seriesLine.label">
            <path :d="seriesLine.path" :stroke="seriesLine.color" fill="none" stroke-width="2.5" stroke-linejoin="round" />
            <circle v-for="(point, index) in seriesLine.coordinates" :key="index" :cx="point.x" :cy="point.y" r="3.5" :fill="seriesLine.color" class="point">
              <title>{{ point.label }} — {{ seriesLine.label }}: {{ formatValue(point.value) }} {{ unit }}</title>
            </circle>
          </g>
          <text v-for="(label, index) in labels" :key="label.time" :x="label.x" :y="height - 16" :text-anchor="labels.length === 1 ? 'middle' : index === 0 ? 'start' : index === labels.length - 1 ? 'end' : 'middle'">{{ label.label }}</text>
        </svg>
      </div>
      <div class="legend">
        <span><i class="band-key" />Дни с зарегистрированным приступом</span>
        <span v-for="item in series" :key="item.label"><i :style="{ background: item.color }" />{{ item.label }}</span>
      </div>
    </template>
  </article>
</template>

<style scoped>
.trend-card { min-width: 0; padding: 22px; background: var(--md-card); border: 1px solid var(--md-border); border-radius: 20px; box-shadow: 0 5px 20px #4b2c7010; }
h3 { margin: 0 0 6px; color: var(--md-dark); font-size: 17px; }
p { margin: 0 0 10px; color: var(--md-muted); font-size: 13px; line-height: 1.5; }
.chart-scroll { overflow-x: auto; }
svg { display: block; width: 100%; min-width: 460px; height: auto; }
svg text { fill: var(--md-muted); font-size: 11px; }
.grid-line { stroke: var(--md-border); stroke-dasharray: 4 5; }
.point { stroke: var(--md-card); stroke-width: 1.5; }
.legend { display: flex; flex-wrap: wrap; gap: 12px 20px; justify-content: center; color: var(--md-muted); font-size: 12px; }
.legend span { display: inline-flex; gap: 7px; align-items: center; }
.legend i { width: 10px; height: 10px; border-radius: 50%; }
.legend .band-key { background: #d5b9ef; border-radius: 2px; }
.empty { padding: 28px 12px; text-align: center; border-radius: 12px; background: var(--md-soft); }
@media (max-width: 520px) { .trend-card { padding: 16px; } }
</style>
