import { describe, expect, it } from 'vitest'
import { requestStepUp, settleStepUp, useStepUpPrompt } from '~/composables/step-up'
import { ApiError } from '~/request'

function stepUpError(maxAge?: number): ApiError {
  return new ApiError(401, {
    code: 'SECURITY_DENIED_007',
    detail: 'verify again',
    details: maxAge === undefined
      ? undefined
      : { maxAge },
  })
}

describe('step-up prompt', () => {
  it('shows one prompt with the required window and hands every waiting caller the same token', async () => {
    const prompt = useStepUpPrompt()
    expect(prompt.value).toBeNull()

    const first = requestStepUp(stepUpError(300))
    const second = requestStepUp(stepUpError(60))
    expect(first).toBe(second)
    expect(prompt.value).toEqual({ maxAge: 300 })

    settleStepUp('stepped')
    expect(prompt.value).toBeNull()
    expect(await Promise.all([first, second])).toEqual(['stepped', 'stepped'])
  })

  it('opens a new prompt after the last one settled, and cancelling hands back null', async () => {
    const prompt = useStepUpPrompt()
    const asked = requestStepUp(stepUpError())
    expect(prompt.value).toEqual({ maxAge: null })
    settleStepUp(null)
    expect(await asked).toBeNull()

    const again = requestStepUp(stepUpError(120))
    expect(prompt.value).toEqual({ maxAge: 120 })
    settleStepUp('fresh')
    expect(await again).toBe('fresh')
  })
})
