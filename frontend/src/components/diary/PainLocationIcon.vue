<script setup lang="ts">
import type { PainLocation } from '@/types/migraineAttack'
defineProps<{ location: PainLocation }>()
</script>
<template>
  <svg width="56" height="62" viewBox="0 0 64 70" aria-hidden="true">
    <ellipse cx="32" cy="32" rx="21" ry="26" fill="#f4ecfa" stroke="#ac88cb" stroke-width="1.6"/>
    <path d="M11 32c-5-4-7 4-3 9l5 3m40-12c5-4 7 4 3 9l-5 3M24 57v6m16-6v6" fill="none" stroke="#ac88cb" stroke-width="1.6"/>
    <!-- Стороны обозначены относительно человека, а не зрителя. -->
    <ellipse v-if="location === 'LeftSide' || location === 'BothSides'" cx="43" cy="27" rx="10" ry="20" fill="#e79abf" opacity=".8"/>
    <ellipse v-if="location === 'RightSide' || location === 'BothSides'" cx="21" cy="27" rx="10" ry="20" fill="#e79abf" opacity=".8"/>
    <rect v-if="location === 'Forehead'" x="15" y="13" width="34" height="16" rx="8" fill="#e79abf" opacity=".8"/>
    <g v-if="location === 'Temples'" fill="#e79abf"><ellipse cx="15" cy="29" rx="6" ry="10"/><ellipse cx="49" cy="29" rx="6" ry="10"/></g>
    <ellipse v-if="location === 'Occiput'" cx="32" cy="45" rx="17" ry="11" fill="#e79abf" opacity=".8"/>
    <text v-if="location === 'Other'" x="32" y="42" font-size="26" text-anchor="middle" fill="#8658bf">?</text>
    <path v-else-if="location !== 'Occiput'" d="M22 34h5m10 0h5m-10 1-2 9h4m-7 6q5 3 10 0" fill="none" stroke="#987fae" stroke-width="1.2" stroke-linecap="round"/>
  </svg>
</template>
