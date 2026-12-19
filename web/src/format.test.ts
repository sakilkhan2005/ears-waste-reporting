import { describe, expect, it } from 'vitest'
import { date, kg, month } from './format'

describe('format', () => {
  it('shows kg with thousands separators', () => {
    expect(kg(31482.6)).toBe('31,482.6 kg')
    expect(kg(null)).toBe('–')
    expect(kg(-31.5)).toBe('-31.5 kg')
  })
  it('shows dates the Australian way without shifting the day', () => {
    expect(date('2025-04-30')).toBe('30/04/2025')
    expect(date(null)).toBe('–')
  })
  it('shows reporting months', () => {
    expect(month('2025-04')).toBe('Apr 2025')
    expect(month('unknown')).toBe('unknown')
  })
})
