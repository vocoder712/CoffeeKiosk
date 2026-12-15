export interface Product {
  id: string
  name: string
  recipe: string
  basePriceFen: number
  supportsMilk: boolean
}

export const choices = {
  size: { medium: '中杯 350ml', large: '大杯 500ml' },
  temperature: { hot: '热饮', iced: '冰饮' },
  sugar: { none: '无糖', half: '半糖', full: '全糖' },
  milk: { less: '少奶', standard: '标准奶', extra: '多奶' },
}
export type Options = {
  size: keyof typeof choices.size
  temperature: keyof typeof choices.temperature
  sugar: keyof typeof choices.sugar
  milk: keyof typeof choices.milk | null
}
export type Order = {
  orderId: string
  productName: string
  options: Options
  amountFen: number
  payUrl: string | null
  paymentWarning: string | null
  pickupNumber: string
  status: 'PENDING_PAYMENT' | 'PAYMENT_CLOSED' | 'PAID' | 'BREWING' | 'COMPLETED' | 'BREW_FAILED'
}

export function describe(o: Options) {
  return [choices.size[o.size], choices.temperature[o.temperature], choices.sugar[o.sugar],
    o.milk && choices.milk[o.milk]].filter(Boolean).join(' · ')
}

export const yuan = (fen: number) => '¥' + (fen / 100).toFixed(2)

export class ApiError extends Error {
  constructor(public status: number, message: string) { super(message) }
}

export async function api<T>(path: string, body?: object): Promise<T> {
  const response = await fetch('/api/' + path, body && {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  })
  if (!response.ok) {
    const message = response.headers.get('content-type')?.includes('json')
      ? (await response.json()).error : undefined
    throw new ApiError(response.status, message ?? '服务暂时不可用，请重试。')
  }
  return response.status === 204 ? undefined as T : response.json()
}
