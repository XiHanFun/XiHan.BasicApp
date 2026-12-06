import { describe, expect, it } from 'vitest'
import { emptyStepUpRuleForm, stepUpRuleProblems } from '@/modules/access/views/step-up-rules/use-step-up-rules'

function t(key: string, values?: Record<string, unknown>) {
  return `${key}${values
    ? JSON.stringify(values)
    : ''}`
}

describe('二次验证规则的表单', () => {
  it('提交前查出必填项：新建要选操作，有效期要填；编辑不再选操作', () => {
    const blank = {
      ...emptyStepUpRuleForm(),
      maxAge: null,
    }
    expect(stepUpRuleProblems(t, blank, false)).toEqual({
      operationId: 'common.messages.field_required{"field":"access.step_up_rules.fields.operation"}',
      maxAge: 'common.messages.field_required{"field":"access.step_up_rules.fields.max_age"}',
    })
    expect(stepUpRuleProblems(t, { ...blank, maxAge: 300 }, true)).toEqual({ operationId: false, maxAge: false })
    expect(stepUpRuleProblems(t, {
      ...emptyStepUpRuleForm(),
      operationId: 'users.delete',
    }, false)).toEqual({ operationId: false, maxAge: false })
  })
})
