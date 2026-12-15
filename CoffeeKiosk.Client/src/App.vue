<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import QRCode from 'qrcode'
import { api, ApiError, choices, describe, yuan, type Order, type Options, type Product } from './api'
import Cup from './Cup.vue'
import Checkout from './Checkout.vue'

const checkoutId = new URLSearchParams(location.search).get('pay')
const menu = ref<Product[]>([])
const product = ref<Product>()
const editing = ref(false)
const options = ref<Options>({ size: 'medium', temperature: 'hot', sugar: 'half', milk: null })
const labels = { size: '杯型', temperature: '温度', sugar: '糖度', milk: '奶量' }
const fields = computed(() => (Object.keys(labels) as (keyof Options)[])
  .filter(key => key !== 'milk' || product.value?.supportsMilk))
const price = ref<number>()
const order = ref<Order>()
const requestId = ref('')
const busy = ref(false)
const error = ref('')
const checking = ref(false)
const qr = ref('')
const payUrl = ref('')
const simulated = computed(() => payUrl.value.startsWith(location.origin + '/?pay='))
const steps = ['选择', '定制', '支付', '取杯']
const stage = computed(() => order.value ? (order.value.status === 'PENDING_PAYMENT' ? 2 : 3) : editing.value ? 1 : 0)
const done = computed(() => order.value?.status === 'COMPLETED' || order.value?.status === 'BREW_FAILED')
const heading = ref<HTMLElement>()
const statusText = {
  PAID: '已支付，等待制作', BREWING: '咖啡正在制作中', COMPLETED: '咖啡做好了，请取杯',
  BREW_FAILED: '制作未完成', PENDING_PAYMENT: '扫码完成支付',
}
const title = computed(() => order.value ? statusText[order.value.status]
  : editing.value ? '定制你的' + product.value?.name : '今天，喝点喜欢的。')

watch(stage, async () => {
  await nextTick()
  heading.value?.focus()
})

function report(e: unknown) {
  error.value = e instanceof ApiError ? e.message : '暂时无法连接咖啡机，请重试。'
  if (!(e instanceof ApiError)) console.error(e)
}

async function loadMenu() {
  busy.value = true
  error.value = ''
  try {
    menu.value = await api<Product[]>('menu')
    product.value = menu.value.find(p => p.id === 'latte') ?? menu.value[0]
  } catch (e) {
    report(e)
  } finally {
    busy.value = false
  }
}

function edit() {
  options.value = { size: 'medium', temperature: 'hot', sugar: 'half',
    milk: product.value!.supportsMilk ? 'standard' : null }
  editing.value = true
}

let revision = 0
async function quote() {
  const current = ++revision
  price.value = undefined
  requestId.value = ''
  error.value = ''
  if (!editing.value) return
  try {
    const result = await api<{ amountFen: number }>('quotes',
      { productId: product.value!.id, options: options.value })
    if (current === revision) price.value = result.amountFen
  } catch (e) {
    if (current === revision) report(e)
  }
}
watch([editing, options], quote, { deep: true })

function selectOption(key: keyof Options, event: Event) {
  const index = (event as CustomEvent).detail.index
  options.value = { ...options.value, [key]: Object.keys(choices[key])[index] }
}

// getRandomValues also works over HTTP on a kiosk LAN.
function newId() {
  const hex = Array.from(crypto.getRandomValues(new Uint8Array(16)), x => x.toString(16).padStart(2, '0')).join('')
  return [hex.slice(0, 8), hex.slice(8, 12), hex.slice(12, 16), hex.slice(16, 20), hex.slice(20)].join('-')
}

async function createOrder() {
  if (busy.value || price.value === undefined) return
  busy.value = true
  error.value = ''
  requestId.value ||= newId()
  try {
    const result = await api<Order>('orders', { requestId: requestId.value,
      productId: product.value!.id, options: options.value, quotedAmountFen: price.value })
    sessionStorage.setItem('kiosk-order', JSON.stringify({ id: result.orderId, url: result.payUrl }))
    order.value = result
    track(result.orderId, result.payUrl)
  } catch (e) {
    if (e instanceof ApiError && e.status === 409) await quote()
    report(e)
  } finally {
    busy.value = false
  }
}

let timer: number
const activeId = ref('')
function track(id: string, url: string | null) {
  activeId.value = id
  if (url) {
    payUrl.value = new URL(url, location.origin).href
    QRCode.toDataURL(payUrl.value, { width: 248, margin: 4, color: { dark: '#281b15' } })
      .then(image => { if (activeId.value === id) qr.value = image })
      .catch(report)
  }
  checkStatus()
}

async function checkStatus() {
  if (checking.value || done.value) return
  window.clearTimeout(timer)
  const id = activeId.value
  checking.value = true
  try {
    const result = await api<Order>('orders/' + id)
    if (activeId.value === id) {
      order.value = result
      error.value = ''
    }
  } catch (e) {
    if (activeId.value === id) report(e)
  } finally {
    checking.value = false
    if (activeId.value === id && !done.value) timer = window.setTimeout(checkStatus, 1500)
  }
}

function reset() {
  window.clearTimeout(timer)
  activeId.value = ''
  order.value = undefined
  editing.value = false
  sessionStorage.removeItem('kiosk-order')
  qr.value = payUrl.value = ''
  loadMenu()
}

onMounted(() => {
  if (checkoutId) return
  const saved = sessionStorage.getItem('kiosk-order')
  if (saved) {
    const { id, url } = JSON.parse(saved)
    track(id, url)
  } else loadMenu()
})
onUnmounted(() => window.clearTimeout(timer))
</script>

<template>
  <Checkout v-if="checkoutId" :id="checkoutId" />
  <div v-else class="shell">
    <header>
      <div class="brand">
        <svg width="40" height="40" viewBox="0 0 40 40" aria-hidden="true">
          <rect width="40" height="40" rx="14" fill="currentColor"/>
          <path fill="#fff5e8" d="M9 16h19v6a9.5 9.5 0 0 1-19 0Z"/>
          <path d="M27 17c8-2 7 9-1 8M10 32h18M16 6c-3 4 3 4 0 7m6-7c-3 4 3 4 0 7" fill="none" stroke="#fff5e8" stroke-width="2" stroke-linecap="round"/>
        </svg>
        Coffee Kiosk
      </div>
      <ol class="steps" aria-label="点单进度">
        <li v-for="(step, i) in steps" :key="step" :class="{ past: i < stage }"
          :aria-current="i === stage ? 'step' : undefined">
          <span>{{ i < stage ? '✓' : i + 1 }}</span>{{ step }}
        </li>
      </ol>
    </header>

    <main v-if="!order && activeId" class="cashier">
      <p role="status">{{ error || '正在恢复订单…' }}</p>
      <md-text-button v-if="error" @click="reset">返回首页</md-text-button>
    </main>
    <main v-else>
      <h1 ref="heading" tabindex="-1" class="md-typescale-headline-large" aria-live="polite">{{ title }}</h1>
      <p class="intro">{{ ['选择咖啡，开启专属于你的风味。', '每一口，都刚刚好。',
        simulated ? '请使用模拟收银台完成支付，不会实际扣款。' : '请使用支付宝沙箱客户端扫码。', ''][stage] }}</p>

      <div v-if="!order" class="layout">
        <section v-if="!editing" aria-label="选择饮品">
          <h2 class="md-typescale-title-medium">人气推荐</h2>
          <p v-if="busy">正在加载菜单…</p>
          <p v-else-if="!menu.length && !error">暂无可售饮品</p>
          <label v-for="item in menu" :key="item.id" class="product" :class="{ selected: item.id === product?.id }">
            <input v-model="product" type="radio" name="product" :value="item">
            <Cup :kind="item.id" />
            <span class="description">
              <strong class="md-typescale-title-large">{{ item.name }}</strong>
              <span>{{ item.recipe }}</span>
              <b>¥ {{ item.basePriceFen / 100 }}</b>
            </span>
            <span class="mark" aria-hidden="true">{{ item.id === product?.id ? '✓' : '' }}</span>
            <md-ripple />
          </label>
          <md-text-button v-if="!menu.length && !busy" @click="loadMenu">刷新菜单</md-text-button>
        </section>
        <section v-else aria-label="定制规格">
          <div v-for="field in fields" :key="field" class="field">
            <h2 class="md-typescale-title-medium">{{ labels[field] }}</h2>
            <md-outlined-segmented-button-set :aria-label="labels[field]"
              @segmented-button-set-selection="selectOption(field, $event)">
              <md-outlined-segmented-button v-for="(label, value) in choices[field]" :key="value"
                :disabled="busy" :selected="options[field] === value" :label="label" />
            </md-outlined-segmented-button-set>
          </div>
          <md-text-button :disabled="busy" @click="editing = false">← 返回选择</md-text-button>
        </section>

        <aside v-if="product" class="summary">
          <div class="art">
            <svg viewBox="0 0 400 244" aria-hidden="true">
              <circle cx="200" cy="210" r="185" fill="#e7a674"/>
              <circle cx="200" cy="210" r="155" fill="#f4c394"/>
              <path d="M0 184Q130 144 256 209T400 162V244H0" fill="#a45432"/>
              <path d="M0 223Q136 252 244 194T400 179V244H0" fill="#763b28"/>
              <g stroke="#fff3d8" stroke-width="4" fill="none" stroke-linecap="round">
                <path d="M181 70c-18-19 12-24 0-38m21 31c-19-15 11-27-1-42m20 48c-14-15 14-20 0-35"/>
              </g>
              <path fill="#fff5d8" d="M79 82q0 17 15 18-15 1-15 18 0-17-15-18 15-1 15-18m230-33q0 15 13 16-13 1-13 16 0-15-13-16 13-1 13-16m24 40q0 9 8 10-8 1-8 10 0-9-8-10 8-1 8-10"/>
            </svg>
            <Cup :kind="product.id" />
          </div>
          <div class="summary-content">
            <div class="line">
              <strong class="md-typescale-title-large">{{ product.name }}</strong>
              <strong aria-live="polite">{{ editing ? (price ? yuan(price) : '—') : yuan(product.basePriceFen) }}</strong>
            </div>
            <p>{{ editing ? describe(options) : '杯型、温度与糖度均可定制' }}</p>
            <p v-if="error" role="alert">{{ error }}</p>
            <md-filled-button v-if="!editing" @click="edit">选好了，去定制　→</md-filled-button>
            <md-filled-button v-else-if="!price && error" @click="quote">重新报价</md-filled-button>
            <md-filled-button v-else :disabled="busy || !price" @click="createOrder">确认定制并下单　→</md-filled-button>
          </div>
        </aside>
        <p v-else-if="error" role="alert">{{ error }}</p>
      </div>

      <div v-else class="layout order">
        <section class="receipt">
          <p class="eyebrow">订单详情</p>
          <div class="line">
            <strong class="md-typescale-title-large">{{ order.productName }}</strong>
            <strong>{{ yuan(order.amountFen) }}</strong>
          </div>
          <p>{{ describe(order.options) }}</p>
          <small>订单编号　{{ order.orderId }}</small>
          <p v-if="error" role="alert">{{ error }}</p>
          <md-text-button v-if="stage === 2" @click="reset">返回首页</md-text-button>
        </section>
        <section v-if="stage === 2" class="payment">
          <img v-if="qr" :src="qr" width="224" height="224" alt="支付二维码">
          <p role="status"><md-circular-progress indeterminate />等待支付确认</p>
          <md-filled-button v-if="simulated" :href="payUrl">打开模拟收银台　→</md-filled-button>
          <md-text-button :disabled="checking" @click="checkStatus">查询支付结果</md-text-button>
        </section>
        <section v-else class="progress">
          <md-circular-progress v-if="!done" indeterminate aria-label="制作中" />
          <span v-else class="result-icon" :class="{ failed: order.status === 'BREW_FAILED' }">
            {{ order.status === 'COMPLETED' ? '✓' : '!' }}
          </span>
          <p v-if="order.status === 'BREW_FAILED'" role="alert">订单已支付，请保留订单编号并联系工作人员。</p>
          <template v-else>
            <p>您的取餐号</p>
            <strong class="md-typescale-display-large">{{ order.pickupNumber }}</strong>
            <p>{{ done ? '请在出杯口领取咖啡' : '支付成功，请稍候' }}</p>
          </template>
          <md-filled-button v-if="done" @click="reset">返回首页</md-filled-button>
        </section>
      </div>
    </main>
  </div>
</template>
