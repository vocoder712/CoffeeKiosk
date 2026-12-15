<script setup lang="ts">
import { useId } from 'vue'
defineProps<{ kind: string }>()
const id = useId()
</script>

<template>
  <svg viewBox="0 0 200 166" aria-hidden="true" fill="none">
    <defs>
      <linearGradient :id="id" x1="0" y1="0" x2="1" y2=".4">
        <stop stop-color="#ffe6c7"/><stop offset=".48" stop-color="#fff6e1"/><stop offset="1" stop-color="#d89b70"/>
      </linearGradient>
    </defs>
    <ellipse cx="103" cy="134" rx="77" ry="20" fill="#421704" opacity=".19"/>
    <ellipse cx="95" cy="125" rx="82" ry="25" fill="#bd7753"/>
    <ellipse cx="95" cy="121" rx="82" ry="26" fill="#fbe6cb"/>
    <ellipse cx="95" cy="119" rx="67" ry="19" fill="#d5a37e"/>
    <ellipse cx="105" cy="121" rx="46" ry="13" fill="#9f5b3b"/>
    <path d="M145 69C198 45 189 107 142 104" stroke="#ad6743" stroke-width="13"/>
    <path d="M145 65C198 41 189 103 142 100" stroke="#ffe4be" stroke-width="11"/>
    <path d="M34 58C35 102 51 129 94 129S153 102 154 58" :fill="'url(#'+id+')'"/>
    <path d="M38 74C51 98 64 118 97 121Q53 123 38 74" fill="#c1825f" opacity=".46"/>
    <ellipse cx="94" cy="58" rx="60" ry="28" fill="#fff6e2"/>
    <ellipse cx="94" cy="58" rx="54" ry="23" fill="#b5652d"/>
    <ellipse cx="94" cy="60" rx="51" ry="20" :fill="kind === 'americano' ? '#482313' : '#d28a4d'"/>
    <g v-if="kind === 'latte'" fill="#fff4d9">
      <path d="M91 76C84 63 54 61 60 48C57 65 128 63 126 47C134 62 100 63 91 76Z"/>
      <path d="M93 67C81 57 69 59 69 48C77 59 111 58 117 48C117 57 110 57 93 67Z"/>
      <path d="M93 59C62 46 86 40 93 48C107 39 119 48 93 59Z"/>
      <path d="M94 51L93 78L89 68Z"/>
    </g>
    <g v-else-if="kind === 'cappuccino'">
      <ellipse cx="94" cy="58" rx="48" ry="19" fill="#fff1d3"/>
      <path d="M92 70C40 50 83 43 93 52C103 44 143 49 92 70" fill="#c78449"/>
      <path d="M65 52l2 1m9 14l2 1m45-6l5-1M103 45l4 1m-37 0l3 1" stroke="#ae693b" stroke-width="2"/>
    </g>
    <path v-else d="M58 58Q76 39 126 49M56 63l4 3m65 1l6-4" stroke="#b7703d" stroke-width="3" stroke-linecap="round"/>
  </svg>
</template>
