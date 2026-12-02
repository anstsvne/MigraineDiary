<script setup lang="ts">
defineProps<{ name: string; size?: number }>()
</script>

<template>
  <svg :width="size ?? 24" :height="size ?? 24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
    <template v-if="name === 'brain'"><path d="M12 5c-1-3-5-3-6 0-3 0-4 3-3 5-2 2-1 6 2 7 0 3 4 4 6 2l1-2 1 2c2 2 6 1 6-2 3-1 4-5 2-7 1-2 0-5-3-5-1-3-5-3-6 0v12"/><path d="M6 5c0 2 1 3 3 3M3 10c2 0 3 1 3 3m0 4c2 0 3-1 3-3m9-9c0 2-1 3-3 3m6 2c-2 0-3 1-3 3m0 4c-2 0-3-1-3-3"/></template>
    <template v-else-if="name === 'home'"><path d="m3 10 9-7 9 7v10h-6v-6H9v6H3z"/></template>
    <template v-else-if="name === 'calendar'"><rect x="3" y="5" width="18" height="16" rx="2"/><path d="M7 3v4m10-4v4M3 10h18m-14 4h2m3 0h2m3 0h1m-11 4h2m3 0h2"/></template>
    <template v-else-if="name === 'chart'"><path d="M4 20h16M6 16v-4m6 4V7m6 9V3"/></template>
    <template v-else-if="name === 'user'"><circle cx="12" cy="7" r="4"/><path d="M4 21v-2a8 8 0 0 1 16 0v2z"/></template>
    <template v-else-if="name === 'history'"><path d="M3 12a9 9 0 1 1 2.6 6.4M3 5v7h7m2-5v5l3 2"/></template>
    <template v-else-if="name === 'clock'"><circle cx="12" cy="12" r="9"/><path d="M12 6v6l4 2"/></template>
    <template v-else-if="name === 'plus'"><circle cx="12" cy="12" r="9"/><path d="M12 8v8m-4-4h8"/></template>
    <template v-else-if="name === 'left'"><path d="m15 5-7 7 7 7"/></template>
    <template v-else-if="name === 'right'"><path d="m9 5 7 7-7 7"/></template>
    <template v-else-if="name === 'close'"><path d="m6 6 12 12M18 6 6 18"/></template>
    <template v-else-if="name === 'logout'"><path d="M10 3H4v18h6m5-15 6 6-6 6m-6-6h12"/></template>
    <template v-else-if="name === 'pulse'"><path d="M3 12h4l3-7 4 14 3-7h4"/></template>
    <template v-else-if="name === 'download'"><path d="M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5"/></template>
    <template v-else-if="name === 'pill'"><path d="M8 20a5 5 0 0 1-4-8l8-8a5 5 0 0 1 8 8l-8 8a5 5 0 0 1-4 0Zm0-12 8 8"/></template>
  </svg>
</template>
