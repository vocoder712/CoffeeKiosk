<script setup lang="ts">
import { ref, onMounted } from 'vue'
import { api, describe, yuan, type Order } from './api'

const props = defineProps<{ id: string }>()
const order = ref<Order>()
const message = ref('')
const busy = ref(false)
const paid = ref(false)
const sameDevice = JSON.parse(sessionStorage.getItem('kiosk-order') ?? 'null')?.id === props.id

async function checkout(confirm: boolean) {
  busy.value = true
  message.value = ''
  try {
    if (confirm) await api('mock-payments/' + props.id + '/pay', {})
    order.value = await api<Order>('orders/' + props.id)
    paid.value = order.value.status !== 'PENDING_PAYMENT'
    if (sameDevice && paid.value) location.replace('/')
  } catch (error) {
    message.value = (error as Error).message
  } finally {
    busy.value = false
  }
}

onMounted(() => checkout(false))
</script>

<template>
  <main class="cashier">
    <p class="eyebrow">模拟收银台</p>
    <h1 class="md-typescale-headline-large">{{ paid ? '付款已确认' : '确认模拟付款' }}</h1>
    <p>仅用于演示，不会扣除真实资金。</p>
    <div v-if="order" class="receipt">
      <strong>{{ order.productName }}</strong>
      <p>{{ describe(order.options) }}</p>
      <b class="md-typescale-display-small">{{ yuan(order.amountFen) }}</b>
    </div>
    <p v-if="message" role="alert">{{ message }}</p>
    <md-filled-button v-if="!paid" :disabled="busy" @click="checkout(!!order)">
      {{ order ? '确认模拟支付' : '重新加载' }}
    </md-filled-button>
    <p v-else role="status">请回到咖啡机查看制作进度。</p>
    <md-text-button v-if="sameDevice" href="/">取消并返回</md-text-button>
  </main>
</template>
