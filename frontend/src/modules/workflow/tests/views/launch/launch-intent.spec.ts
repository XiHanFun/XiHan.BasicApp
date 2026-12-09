import { describe, expect, it } from 'vitest'
import { stashLaunchIntent, takeLaunchIntent } from '@/modules/workflow/views/launch/launch-intent'

describe('发起中心的深链意图', () => {
  it('记下的流程交给重建后的实例，只取一次', () => {
    expect(takeLaunchIntent()).toBeNull()
    stashLaunchIntent('demo-leave-form')
    expect(takeLaunchIntent()).toBe('demo-leave-form')
    expect(takeLaunchIntent()).toBeNull()
  })

  it('后记下的覆盖先记下的', () => {
    stashLaunchIntent('demo-expense')
    stashLaunchIntent('demo-leave-form')
    expect(takeLaunchIntent()).toBe('demo-leave-form')
  })
})
