import { afterEach, describe, expect, test, vi } from 'vitest'
import { progressAt, scrollYFor, throttle } from './progress'

// A 2,000 px article starting 100 px down the page, read in an 800 px window.
const body = { top: 100, height: 2000 }
const viewport = 800

describe('progressAt', () => {
  test.each([
    [0, 35], // the first screen already shows 700 px of the body
    [500, 60],
    [1300, 100], // the end is at the bottom edge
    [5000, 100],
  ])('at scroll %i the reader has seen %i%%', (scrollY, percent) => {
    expect(progressAt(scrollY, viewport, body)).toBe(percent)
  })

  test('is 0 while the body is still below the window', () => {
    expect(progressAt(0, viewport, { top: 1000, height: 2000 })).toBe(0)
  })

  test('is 0 for an empty body', () => {
    expect(progressAt(0, viewport, { top: 100, height: 0 })).toBe(0)
  })
})

describe('scrollYFor', () => {
  test.each([40, 60, 83, 99])('scrolling there gives %i%% again', (percent) => {
    expect(progressAt(scrollYFor(percent, viewport, body), viewport, body)).toBe(percent)
  })

  test('never scrolls above the top of the page', () => {
    expect(scrollYFor(10, viewport, body)).toBe(0)
  })
})

describe('throttle', () => {
  afterEach(() => vi.useRealTimers())

  test('runs the first value at once, then the latest one per interval', () => {
    vi.useFakeTimers()
    const run = vi.fn()
    const throttled = throttle(run, 1000)

    throttled.push(1)
    throttled.push(2)
    throttled.push(3)
    expect(run.mock.calls).toEqual([[1]])

    vi.advanceTimersByTime(999)
    expect(run).toHaveBeenCalledTimes(1)
    vi.advanceTimersByTime(1)
    expect(run.mock.calls).toEqual([[1], [3]])

    // Nothing new: the next interval passes quietly, and the value after it runs at once.
    vi.advanceTimersByTime(1000)
    expect(run).toHaveBeenCalledTimes(2)
    throttled.push(4)
    expect(run.mock.calls).toEqual([[1], [3], [4]])
  })

  test('flush runs the waiting value now, and only once', () => {
    vi.useFakeTimers()
    const run = vi.fn()
    const throttled = throttle(run, 1000)

    throttled.push(1)
    throttled.push(2)
    throttled.flush()
    expect(run.mock.calls).toEqual([[1], [2]])

    vi.advanceTimersByTime(5000)
    throttled.flush()
    expect(run).toHaveBeenCalledTimes(2)
  })
})
