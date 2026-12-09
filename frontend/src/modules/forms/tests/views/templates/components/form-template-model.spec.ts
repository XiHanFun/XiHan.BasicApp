/**
 * 表单模板元数据表单（form-template-model.ts）的单元测试
 *
 * 锁定：编码规则与后端一致、编辑时不查编码；入参里空文本换成 null、新增不带草稿、修改带上并发戳与给定的草稿
 */
import type { FormTemplateDetail } from '@/modules/forms/views/templates/components/form-template-model'
import { describe, expect, it } from 'vitest'
import {
  checkFormTemplateForm,
  createDefaultFormTemplateForm,
  toFormTemplateCreateInput,
  toFormTemplateForm,
  toFormTemplateUpdateInput,
} from '@/modules/forms/views/templates/components/form-template-model'

const detail: FormTemplateDetail = {
  id: '0193f0aa-0000-7000-8000-00000000d001',
  templateCode: 'leave',
  templateName: 'Leave',
  category: 'HR',
  description: null,
  status: 'Active',
  draftSchema: '{"schemaVersion":1,"settings":{},"children":[]}',
  publishedVersion: 2,
  order: 3,
  concurrencyStamp: 'stamp-1',
  createdAt: '2026-12-01T08:00:00+00:00',
  modifiedAt: null,
}

describe('校验', () => {
  it('新增时编码必填，字母或数字开头，只能带点、短横线与下划线', () => {
    const form = {
      ...createDefaultFormTemplateForm(),
      templateName: 'Leave',
    }

    expect(checkFormTemplateForm(form, false)).toEqual({ templateCode: 'forms.templates.template_code_required' })
    expect(checkFormTemplateForm({ ...form, templateCode: '-leave' }, false)).toEqual({ templateCode: 'forms.templates.template_code_invalid' })
    expect(checkFormTemplateForm({ ...form, templateCode: 'leave request' }, false)).toEqual({ templateCode: 'forms.templates.template_code_invalid' })
    expect(checkFormTemplateForm({ ...form, templateCode: 'HR.leave_v2-a' }, false)).toEqual({})
  })

  it('名称必填；编辑时编码不能改，不再查', () => {
    expect(checkFormTemplateForm({
      ...toFormTemplateForm(detail),
      templateName: '  ',
    }, true)).toEqual({ templateName: 'forms.templates.template_name_required' })
    expect(checkFormTemplateForm({
      ...toFormTemplateForm(detail),
      templateCode: '',
    }, true)).toEqual({})
  })
})

describe('入参', () => {
  it('新增去掉首尾空白，空文本换成 null，不带草稿', () => {
    expect(toFormTemplateCreateInput({
      templateCode: ' leave ',
      templateName: ' Leave ',
      category: ' ',
      description: 'For HR',
      order: 1,
    })).toEqual({
      templateCode: 'leave',
      templateName: 'Leave',
      category: null,
      description: 'For HR',
      draftSchema: null,
      order: 1,
    })
  })

  it('修改带上详情的并发戳与给定的草稿', () => {
    expect(toFormTemplateUpdateInput(detail, {
      ...toFormTemplateForm(detail),
      description: ' Note ',
    }, '{"draft":true}')).toEqual({
      id: detail.id,
      concurrencyStamp: 'stamp-1',
      templateName: 'Leave',
      draftSchema: '{"draft":true}',
      category: 'HR',
      description: 'Note',
      order: 3,
    })
  })
})
