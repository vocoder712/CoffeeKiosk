<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import QRCode from 'qrcode'
import { api, ApiError, choices, describe, yuan, type Order, type Options, type Product } from './api'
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
const activeId = ref('')
type Submission = { requestId: string; productId: string; productName: string; options: Options; quotedAmountFen: number }
const submission = ref<Submission>()
const busy = ref(false)
const error = ref('')
const checking = ref(false)
const qr = ref('')
const payUrl = ref('')
const simulated = computed(() => payUrl.value.startsWith(location.origin + '/?pay='))
const steps = ['选择', '定制', '支付', '取杯']
const closed = computed(() => order.value?.status === 'PAYMENT_CLOSED')
const stage = computed(() => {
  if (order.value) return order.value.status === 'PENDING_PAYMENT' || closed.value ? 2 : 3
  if (submission.value || activeId.value) return 2
  return editing.value ? 1 : 0
})
const done = computed(() => closed.value || order.value?.status === 'COMPLETED' || order.value?.status === 'BREW_FAILED')
const heading = ref<HTMLElement>()
const statusText = {
  PAID: '已支付，等待制作', BREWING: '咖啡正在制作中', COMPLETED: '咖啡做好了，请取杯',
  BREW_FAILED: '制作未完成', PENDING_PAYMENT: '扫码完成支付',
  PAYMENT_CLOSED: '支付已关闭',
}
const title = computed(() => {
  if (submission.value) return error.value ? '暂时无法获取支付码' : '正在准备支付码'
  if (order.value) return statusText[order.value.status]
  return editing.value ? '定制你的' + product.value?.name : '今天，喝点喜欢的。'
})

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

function createOrder() {
  if (submission.value || price.value === undefined) return
  const draft = {
    requestId: newId(), productId: product.value!.id, productName: product.value!.name,
    options: { ...options.value }, quotedAmountFen: price.value,
  }
  sessionStorage.setItem('kiosk-order', JSON.stringify({ draft }))
  submit(draft)
}

async function submit(draft: Submission) {
  submission.value = draft
  error.value = ''
  const { requestId, productId, options, quotedAmountFen } = draft
  try {
    const result = await api<Order>('orders', { requestId, productId, options, quotedAmountFen })
    if (submission.value?.requestId !== requestId) return
    submission.value = undefined
    sessionStorage.setItem('kiosk-order', JSON.stringify({ id: result.orderId, url: result.payUrl }))
    order.value = result
    track(result.orderId, result.payUrl)
  } catch (e) {
    if (submission.value?.requestId !== requestId) return
    if (e instanceof ApiError && (e.status === 409 || e.status === 400)) {
      submission.value = undefined
      sessionStorage.removeItem('kiosk-order')
      if (editing.value) quote()
      else loadMenu()
    }
    report(e)
  }
}

let timer: number
function track(id: string, url: string | null) {
  activeId.value = id
  if (url) {
    payUrl.value = url.startsWith('/') ? new URL(url, location.origin).href : url
    QRCode.toDataURL(payUrl.value, { width: 248, margin: 4, color: { dark: '#281b15' } })
      .then(image => { if (activeId.value === id) qr.value = image })
      .catch(e => { if (activeId.value === id) report(e) })
  }
  checkStatus()
}

async function checkStatus() {
  if (checking.value || done.value || !activeId.value) return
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
    if (activeId.value === id) {
      checking.value = false
      if (!done.value) timer = window.setTimeout(checkStatus, 1500)
    }
  }
}

function reset() {
  window.clearTimeout(timer)
  activeId.value = ''
  checking.value = false
  submission.value = undefined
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
    const { id, url, draft } = JSON.parse(saved)
    if (draft) submit(draft)
    else track(id, url)
  } else loadMenu()
})
onUnmounted(() => window.clearTimeout(timer))
</script>

<template>
  <Checkout v-if="checkoutId" :id="checkoutId" />
  <div v-else class="shell">
    <header>
      <div class="brand">
        <md-icon aria-hidden="true">coffee_maker</md-icon>
        Coffee Kiosk
      </div>
      <ol class="steps" aria-label="点单进度">
        <li v-for="(step, i) in steps" :key="step" :class="{ past: i < stage }"
          :aria-current="i === stage ? 'step' : undefined">
          <span><md-icon v-if="i < stage" aria-label="已完成">check</md-icon><template v-else>{{ i + 1 }}</template></span>{{ step }}
        </li>
      </ol>
    </header>

    <main v-if="!order && activeId" class="cashier">
      <p role="status">{{ error || '正在恢复订单…' }}</p>
      <md-text-button v-if="error" @click="reset">返回首页</md-text-button>
    </main>
    <main v-else>
      <h1 ref="heading" tabindex="-1" class="md-typescale-headline-large" aria-live="polite">{{ title }}</h1>
      <p v-if="submission" class="intro">请核对饮品和金额。</p>
      <p v-else-if="closed" class="intro">本次支付已结束，请重新选择饮品。</p>
      <p v-else class="intro">{{ ['选择咖啡，开启专属于你的风味。', '每一口，都刚刚好。',
        simulated ? '请使用模拟收银台完成支付，不会实际扣款。' : '请使用支付宝沙箱客户端扫码，二维码 5 分钟内有效。', ''][stage] }}</p>

      <div v-if="submission" class="layout order">
        <section class="receipt">
          <p class="eyebrow">订单详情</p>
          <div class="line">
            <strong class="md-typescale-title-large">{{ submission.productName }}</strong>
            <strong>{{ yuan(submission.quotedAmountFen) }}</strong>
          </div>
          <p>{{ describe(submission.options) }}</p>
          <md-text-button @click="reset">返回首页</md-text-button>
        </section>
        <section class="payment">
          <template v-if="error">
            <p role="alert">{{ error }}</p>
            <md-filled-button @click="submit(submission)">重新获取支付码</md-filled-button>
          </template>
          <p v-else role="status"><md-circular-progress indeterminate />正在获取支付码…</p>
        </section>
      </div>
      <div v-else-if="!order" class="layout">
        <section v-if="!editing" aria-label="选择饮品">
          <h2 class="md-typescale-title-medium">人气推荐</h2>
          <p v-if="busy">正在加载菜单…</p>
          <p v-else-if="!menu.length && !error">暂无可售饮品</p>
          <label v-for="item in menu" :key="item.id" class="product" :class="{ selected: item.id === product?.id }">
            <input v-model="product" type="radio" name="product" :value="item">
            <span class="drink-icon" :class="item.id" aria-hidden="true">
              <md-icon>{{ item.supportsMilk ? 'local_cafe' : 'coffee' }}</md-icon>
            </span>
            <span class="description">
              <strong class="md-typescale-title-large">{{ item.name }}</strong>
              <span>{{ item.recipe }}</span>
              <b>¥ {{ item.basePriceFen / 100 }}</b>
            </span>
            <md-icon class="mark" aria-hidden="true">{{ item.id === product?.id ? 'check_circle' : 'radio_button_unchecked' }}</md-icon>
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
          <md-text-button :disabled="busy" @click="editing = false">
            <md-icon slot="icon">arrow_back</md-icon>返回选择
          </md-text-button>
        </section>

        <aside v-if="product" class="summary">
          <div class="art" :class="product.id" aria-hidden="true">
            <md-icon>{{ product.supportsMilk ? 'local_cafe' : 'coffee' }}</md-icon>
          </div>
          <div class="summary-content">
            <div class="line">
              <strong class="md-typescale-title-large">{{ product.name }}</strong>
              <strong aria-live="polite">{{ editing ? (price ? yuan(price) : '—') : yuan(product.basePriceFen) }}</strong>
            </div>
            <p>{{ editing ? describe(options) : '杯型、温度与糖度均可定制' }}</p>
            <p v-if="error" role="alert">{{ error }}</p>
            <md-filled-button v-if="!editing" trailing-icon @click="edit">
              选好了，去定制<md-icon slot="icon">arrow_forward</md-icon>
            </md-filled-button>
            <md-filled-button v-else-if="!price && error" @click="quote">重新报价</md-filled-button>
            <md-filled-button v-else :disabled="busy || !price" trailing-icon @click="createOrder">
              确认定制并下单<md-icon slot="icon">arrow_forward</md-icon>
            </md-filled-button>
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
          <md-text-button v-if="stage === 2 && !closed" @click="reset">返回首页</md-text-button>
        </section>
        <section v-if="closed" class="payment">
          <md-filled-button @click="reset">返回首页</md-filled-button>
        </section>
        <section v-else-if="stage === 2" class="payment">
          <img v-if="qr" :src="qr" width="224" height="224" alt="支付二维码">
          <p v-if="order.paymentWarning" role="status">{{ order.paymentWarning }}</p>
          <p v-else role="status"><md-circular-progress indeterminate />等待支付确认</p>
          <md-filled-button v-if="simulated" :href="payUrl" trailing-icon>
            打开模拟收银台<md-icon slot="icon">arrow_forward</md-icon>
          </md-filled-button>
          <md-text-button :disabled="checking" @click="checkStatus">查询支付结果</md-text-button>
        </section>
        <section v-else class="progress">
          <md-circular-progress v-if="!done" indeterminate aria-label="制作中" />
          <md-icon v-else class="result-icon" :class="{ failed: order.status === 'BREW_FAILED' }" aria-hidden="true">
            {{ order.status === 'COMPLETED' ? 'check_circle' : 'error' }}
          </md-icon>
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
