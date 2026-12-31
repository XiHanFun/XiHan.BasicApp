/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

// 由 scripts/gen-contracts.mjs 从 contracts/openapi.json 生成；不要手改，改后端契约后执行 pnpm gen:contracts

import type { CallOptions, RouteDef } from '~/request'
import { invoke } from '~/request'
import type { operations } from './types'

/** 每个操作的 HTTP 落点：方法、路由模板、路由值与查询串里的字段名；其余字段进请求体（GET / DELETE 没有请求体） */
export const routes = {
  'access-logs.get': { method: 'GET', template: '/api/access-logs/{id}', path: ['id'], query: [], success: 200 },
  'access-logs.list': { method: 'POST', template: '/api/access-logs:list', path: [], query: [], success: 200 },
  'ai-assistants.create': { method: 'POST', template: '/api/ai-assistants', path: [], query: [], success: 201 },
  'ai-assistants.delete': { method: 'DELETE', template: '/api/ai-assistants', path: [], query: ['ids'], success: 200 },
  'ai-assistants.get': { method: 'GET', template: '/api/ai-assistants/{id}', path: ['id'], query: [], success: 200 },
  'ai-assistants.list': { method: 'POST', template: '/api/ai-assistants:list', path: [], query: [], success: 200 },
  'ai-assistants.set-default': { method: 'POST', template: '/api/ai-assistants/{id}:set-default', path: ['id'], query: [], success: 200 },
  'ai-assistants.set-status': { method: 'POST', template: '/api/ai-assistants/{id}:set-status', path: ['id'], query: [], success: 200 },
  'ai-assistants.tools': { method: 'GET', template: '/api/ai-assistants:tools', path: [], query: [], success: 200 },
  'ai-assistants.update': { method: 'PUT', template: '/api/ai-assistants/{id}', path: ['id'], query: [], success: 200 },
  'ai-prompts.create': { method: 'POST', template: '/api/ai-prompts', path: [], query: [], success: 201 },
  'ai-prompts.delete': { method: 'DELETE', template: '/api/ai-prompts', path: [], query: ['ids'], success: 200 },
  'ai-prompts.get': { method: 'GET', template: '/api/ai-prompts/{id}', path: ['id'], query: [], success: 200 },
  'ai-prompts.list': { method: 'POST', template: '/api/ai-prompts:list', path: [], query: [], success: 200 },
  'ai-prompts.set-status': { method: 'POST', template: '/api/ai-prompts/{id}:set-status', path: ['id'], query: [], success: 200 },
  'ai-prompts.update': { method: 'PUT', template: '/api/ai-prompts/{id}', path: ['id'], query: [], success: 200 },
  'ai-providers.create': { method: 'POST', template: '/api/ai-providers', path: [], query: [], success: 201 },
  'ai-providers.delete': { method: 'DELETE', template: '/api/ai-providers', path: [], query: ['ids'], success: 200 },
  'ai-providers.get': { method: 'GET', template: '/api/ai-providers/{id}', path: ['id'], query: [], success: 200 },
  'ai-providers.list': { method: 'POST', template: '/api/ai-providers:list', path: [], query: [], success: 200 },
  'ai-providers.set-default': { method: 'POST', template: '/api/ai-providers/{id}:set-default', path: ['id'], query: [], success: 200 },
  'ai-providers.set-status': { method: 'POST', template: '/api/ai-providers/{id}:set-status', path: ['id'], query: [], success: 200 },
  'ai-providers.test': { method: 'POST', template: '/api/ai-providers/{id}:test', path: ['id'], query: [], success: 200 },
  'ai-providers.update': { method: 'PUT', template: '/api/ai-providers/{id}', path: ['id'], query: [], success: 200 },
  'api-credentials.list': { method: 'POST', template: '/api/api-credentials:list', path: [], query: [], success: 200 },
  'api-credentials.set-rate-limit': { method: 'POST', template: '/api/api-credentials:set-rate-limit', path: [], query: [], success: 200 },
  'api-credentials.set-status': { method: 'POST', template: '/api/api-credentials:set-status', path: [], query: [], success: 200 },
  'approvals.get': { method: 'GET', template: '/api/approvals/{id}', path: ['id'], query: ['taskId'], success: 200 },
  'approvals.get-form': { method: 'GET', template: '/api/approvals/{id}:get-form', path: ['id'], query: ['taskId'], success: 200 },
  'approvals.list-cc': { method: 'POST', template: '/api/approvals:list-cc', path: [], query: [], success: 200 },
  'approvals.list-done': { method: 'POST', template: '/api/approvals:list-done', path: [], query: [], success: 200 },
  'approvals.list-started': { method: 'POST', template: '/api/approvals:list-started', path: [], query: [], success: 200 },
  'approvals.presign-attachment': { method: 'GET', template: '/api/approvals/{id}:presign-attachment', path: ['id'], query: ['fileId', 'taskId'], success: 200 },
  'approvals.revoke': { method: 'POST', template: '/api/approvals/{id}:revoke', path: ['id'], query: [], success: 200 },
  'approvals.urge': { method: 'POST', template: '/api/approvals/{id}:urge', path: ['id'], query: [], success: 200 },
  'approvals.withdraw': { method: 'POST', template: '/api/approvals/{id}:withdraw', path: ['id'], query: [], success: 200 },
  'auth.activate-roles': { method: 'POST', template: '/api/auth:activate-roles', path: [], query: [], success: 200 },
  'auth.begin-passkey-login': { method: 'POST', template: '/api/auth:begin-passkey-login', path: [], query: [], success: 200 },
  'auth.captcha': { method: 'POST', template: '/api/auth:captcha', path: [], query: [], success: 200 },
  'auth.external-login': { method: 'POST', template: '/api/auth:external-login', path: [], query: [], success: 200 },
  'auth.lock': { method: 'POST', template: '/api/auth:lock', path: [], query: [], success: 200 },
  'auth.login': { method: 'POST', template: '/api/auth:login', path: [], query: [], success: 200 },
  'auth.login-by-code': { method: 'POST', template: '/api/auth:login-by-code', path: [], query: [], success: 200 },
  'auth.login-by-passkey': { method: 'POST', template: '/api/auth:login-by-passkey', path: [], query: [], success: 200 },
  'auth.login-config': { method: 'GET', template: '/api/auth:login-config', path: [], query: [], success: 200 },
  'auth.logout': { method: 'POST', template: '/api/auth:logout', path: [], query: [], success: 200 },
  'auth.me': { method: 'GET', template: '/api/auth:me', path: [], query: [], success: 200 },
  'auth.permissions': { method: 'GET', template: '/api/auth:permissions', path: [], query: [], success: 200 },
  'auth.refresh': { method: 'POST', template: '/api/auth:refresh', path: [], query: [], success: 200 },
  'auth.register': { method: 'POST', template: '/api/auth:register', path: [], query: [], success: 200 },
  'auth.request-password-reset': { method: 'POST', template: '/api/auth:request-password-reset', path: [], query: [], success: 200 },
  'auth.reset-password': { method: 'POST', template: '/api/auth:reset-password', path: [], query: [], success: 200 },
  'auth.send-login-code': { method: 'POST', template: '/api/auth:send-login-code', path: [], query: [], success: 200 },
  'auth.send-step-up-code': { method: 'POST', template: '/api/auth:send-step-up-code', path: [], query: [], success: 200 },
  'auth.send-two-factor-code': { method: 'POST', template: '/api/auth:send-two-factor-code', path: [], query: [], success: 200 },
  'auth.session-roles': { method: 'GET', template: '/api/auth:session-roles', path: [], query: [], success: 200 },
  'auth.step-up': { method: 'POST', template: '/api/auth:step-up', path: [], query: [], success: 200 },
  'auth.step-up-methods': { method: 'GET', template: '/api/auth:step-up-methods', path: [], query: [], success: 200 },
  'auth.switch-tenant': { method: 'POST', template: '/api/auth:switch-tenant', path: [], query: [], success: 200 },
  'auth.unlock': { method: 'POST', template: '/api/auth:unlock', path: [], query: [], success: 200 },
  'auth.verify-two-factor': { method: 'POST', template: '/api/auth:verify-two-factor', path: [], query: [], success: 200 },
  'bot-configs.create': { method: 'POST', template: '/api/bot-configs', path: [], query: [], success: 201 },
  'bot-configs.delete': { method: 'DELETE', template: '/api/bot-configs', path: [], query: ['ids'], success: 200 },
  'bot-configs.get': { method: 'GET', template: '/api/bot-configs/{id}', path: ['id'], query: [], success: 200 },
  'bot-configs.list': { method: 'POST', template: '/api/bot-configs:list', path: [], query: [], success: 200 },
  'bot-configs.set-default': { method: 'POST', template: '/api/bot-configs/{id}:set-default', path: ['id'], query: [], success: 200 },
  'bot-configs.update': { method: 'PUT', template: '/api/bot-configs/{id}', path: ['id'], query: [], success: 200 },
  'caches.delete': { method: 'DELETE', template: '/api/caches', path: [], query: ['keys'], success: 200 },
  'caches.delete-by-prefix': { method: 'POST', template: '/api/caches:delete-by-prefix', path: [], query: [], success: 200 },
  'caches.inspect': { method: 'GET', template: '/api/caches:inspect', path: [], query: ['key'], success: 200 },
  'caches.keys': { method: 'GET', template: '/api/caches:keys', path: [], query: ['prefix', 'limit', 'continuation'], success: 200 },
  'caches.namespaces': { method: 'GET', template: '/api/caches:namespaces', path: [], query: [], success: 200 },
  'caches.update': { method: 'PUT', template: '/api/caches', path: [], query: [], success: 200 },
  'chat-audit.get': { method: 'GET', template: '/api/chat-audit/{id}', path: ['id'], query: [], success: 200 },
  'chat-audit.list': { method: 'POST', template: '/api/chat-audit:list', path: [], query: [], success: 200 },
  'chat-audit.list-calls': { method: 'POST', template: '/api/chat-audit:list-calls', path: [], query: [], success: 200 },
  'chat-audit.members': { method: 'GET', template: '/api/chat-audit:members', path: [], query: ['conversationId'], success: 200 },
  'chat-calls.accept': { method: 'POST', template: '/api/chat-calls:accept', path: [], query: [], success: 200 },
  'chat-calls.active': { method: 'GET', template: '/api/chat-calls:active', path: [], query: [], success: 200 },
  'chat-calls.hangup': { method: 'POST', template: '/api/chat-calls:hangup', path: [], query: [], success: 200 },
  'chat-calls.ice-servers': { method: 'GET', template: '/api/chat-calls:ice-servers', path: [], query: [], success: 200 },
  'chat-calls.join': { method: 'POST', template: '/api/chat-calls:join', path: [], query: [], success: 200 },
  'chat-calls.ongoing': { method: 'GET', template: '/api/chat-calls:ongoing', path: [], query: ['conversationId'], success: 200 },
  'chat-calls.reject': { method: 'POST', template: '/api/chat-calls:reject', path: [], query: [], success: 200 },
  'chat-calls.settings': { method: 'GET', template: '/api/chat-calls:settings', path: [], query: [], success: 200 },
  'chat-calls.start': { method: 'POST', template: '/api/chat-calls:start', path: [], query: [], success: 200 },
  'chat-conversations.add-members': { method: 'POST', template: '/api/chat-conversations:add-members', path: [], query: [], success: 200 },
  'chat-conversations.assistants': { method: 'GET', template: '/api/chat-conversations:assistants', path: [], query: [], success: 200 },
  'chat-conversations.create-group': { method: 'POST', template: '/api/chat-conversations:create-group', path: [], query: [], success: 200 },
  'chat-conversations.department-tree': { method: 'GET', template: '/api/chat-conversations:department-tree', path: [], query: [], success: 200 },
  'chat-conversations.dissolve': { method: 'POST', template: '/api/chat-conversations:dissolve', path: [], query: [], success: 200 },
  'chat-conversations.hide': { method: 'POST', template: '/api/chat-conversations:hide', path: [], query: [], success: 200 },
  'chat-conversations.leave': { method: 'POST', template: '/api/chat-conversations:leave', path: [], query: [], success: 200 },
  'chat-conversations.mark-read': { method: 'POST', template: '/api/chat-conversations:mark-read', path: [], query: [], success: 200 },
  'chat-conversations.members': { method: 'GET', template: '/api/chat-conversations:members', path: [], query: ['conversationId'], success: 200 },
  'chat-conversations.mine': { method: 'GET', template: '/api/chat-conversations:mine', path: [], query: [], success: 200 },
  'chat-conversations.mute': { method: 'POST', template: '/api/chat-conversations:mute', path: [], query: [], success: 200 },
  'chat-conversations.open-assistant': { method: 'POST', template: '/api/chat-conversations:open-assistant', path: [], query: [], success: 200 },
  'chat-conversations.open-department': { method: 'POST', template: '/api/chat-conversations:open-department', path: [], query: [], success: 200 },
  'chat-conversations.open-single': { method: 'POST', template: '/api/chat-conversations:open-single', path: [], query: [], success: 200 },
  'chat-conversations.pin': { method: 'POST', template: '/api/chat-conversations:pin', path: [], query: [], success: 200 },
  'chat-conversations.read-positions': { method: 'GET', template: '/api/chat-conversations:read-positions', path: [], query: ['conversationId'], success: 200 },
  'chat-conversations.remove-members': { method: 'POST', template: '/api/chat-conversations:remove-members', path: [], query: [], success: 200 },
  'chat-conversations.set-member-role': { method: 'POST', template: '/api/chat-conversations:set-member-role', path: [], query: [], success: 200 },
  'chat-conversations.silence-members': { method: 'POST', template: '/api/chat-conversations:silence-members', path: [], query: [], success: 200 },
  'chat-conversations.transfer-owner': { method: 'POST', template: '/api/chat-conversations:transfer-owner', path: [], query: [], success: 200 },
  'chat-conversations.update-info': { method: 'POST', template: '/api/chat-conversations:update-info', path: [], query: [], success: 200 },
  'chat-conversations.user-options': { method: 'GET', template: '/api/chat-conversations:user-options', path: [], query: ['keyword', 'limit', 'departmentId', 'skip'], success: 200 },
  'chat-conversations.user-profile': { method: 'GET', template: '/api/chat-conversations:user-profile', path: [], query: ['userId'], success: 200 },
  'chat-messages.edit': { method: 'POST', template: '/api/chat-messages:edit', path: [], query: [], success: 200 },
  'chat-messages.fast-upload': { method: 'POST', template: '/api/chat-messages:fast-upload', path: [], query: [], success: 200 },
  'chat-messages.forward': { method: 'POST', template: '/api/chat-messages:forward', path: [], query: [], success: 200 },
  'chat-messages.history': { method: 'GET', template: '/api/chat-messages:history', path: [], query: ['conversationId', 'beforeMessageId', 'aroundMessageId', 'take'], success: 200 },
  'chat-messages.media': { method: 'GET', template: '/api/chat-messages:media', path: [], query: ['conversationId', 'kind', 'beforeMessageId', 'take'], success: 200 },
  'chat-messages.pin': { method: 'POST', template: '/api/chat-messages:pin', path: [], query: [], success: 200 },
  'chat-messages.pinned': { method: 'GET', template: '/api/chat-messages:pinned', path: [], query: ['conversationId'], success: 200 },
  'chat-messages.presign': { method: 'GET', template: '/api/chat-messages:presign', path: [], query: ['conversationId', 'fileId', 'download'], success: 200 },
  'chat-messages.react': { method: 'POST', template: '/api/chat-messages:react', path: [], query: [], success: 200 },
  'chat-messages.recall': { method: 'POST', template: '/api/chat-messages:recall', path: [], query: [], success: 200 },
  'chat-messages.reply-assistant': { method: 'POST', template: '/api/chat-messages:reply-assistant', path: [], query: [], success: 200 },
  'chat-messages.search': { method: 'GET', template: '/api/chat-messages:search', path: [], query: ['conversationId', 'keyword', 'beforeMessageId', 'take'], success: 200 },
  'chat-messages.search-all': { method: 'GET', template: '/api/chat-messages:search-all', path: [], query: ['keyword', 'skip', 'take'], success: 200 },
  'chat-messages.send': { method: 'POST', template: '/api/chat-messages:send', path: [], query: [], success: 200 },
  'chat-messages.unpin': { method: 'POST', template: '/api/chat-messages:unpin', path: [], query: [], success: 200 },
  'codegen-datasources.create': { method: 'POST', template: '/api/codegen-datasources', path: [], query: [], success: 201 },
  'codegen-datasources.delete': { method: 'DELETE', template: '/api/codegen-datasources', path: [], query: ['ids'], success: 200 },
  'codegen-datasources.get': { method: 'GET', template: '/api/codegen-datasources/{id}', path: ['id'], query: [], success: 200 },
  'codegen-datasources.list': { method: 'POST', template: '/api/codegen-datasources:list', path: [], query: [], success: 200 },
  'codegen-datasources.options': { method: 'GET', template: '/api/codegen-datasources:options', path: [], query: [], success: 200 },
  'codegen-datasources.set-status': { method: 'POST', template: '/api/codegen-datasources/{id}:set-status', path: ['id'], query: [], success: 200 },
  'codegen-datasources.test-connection': { method: 'POST', template: '/api/codegen-datasources/{id}:test-connection', path: ['id'], query: [], success: 200 },
  'codegen-datasources.update': { method: 'PUT', template: '/api/codegen-datasources/{id}', path: ['id'], query: [], success: 200 },
  'codegen-histories.get': { method: 'GET', template: '/api/codegen-histories/{id}', path: ['id'], query: [], success: 200 },
  'codegen-histories.list': { method: 'POST', template: '/api/codegen-histories:list', path: [], query: [], success: 200 },
  'codegen-runtime.get-schema': { method: 'GET', template: '/api/codegen-runtime/{id}:get-schema', path: ['id'], query: [], success: 200 },
  'codegen-runtime.list': { method: 'POST', template: '/api/codegen-runtime:list', path: [], query: [], success: 200 },
  'codegen-table-columns.list': { method: 'GET', template: '/api/codegen-table-columns', path: [], query: ['tableId'], success: 200 },
  'codegen-table-columns.save': { method: 'POST', template: '/api/codegen-table-columns:save', path: [], query: [], success: 200 },
  'codegen-tables.db-tables': { method: 'POST', template: '/api/codegen-tables:db-tables', path: [], query: [], success: 200 },
  'codegen-tables.delete': { method: 'DELETE', template: '/api/codegen-tables', path: [], query: ['ids'], success: 200 },
  'codegen-tables.generate': { method: 'POST', template: '/api/codegen-tables/{id}:generate', path: ['id'], query: [], success: 200 },
  'codegen-tables.get': { method: 'GET', template: '/api/codegen-tables/{id}', path: ['id'], query: [], success: 200 },
  'codegen-tables.import': { method: 'POST', template: '/api/codegen-tables:import', path: [], query: [], success: 200 },
  'codegen-tables.list': { method: 'POST', template: '/api/codegen-tables:list', path: [], query: [], success: 200 },
  'codegen-tables.options': { method: 'GET', template: '/api/codegen-tables:options', path: [], query: [], success: 200 },
  'codegen-tables.preview': { method: 'GET', template: '/api/codegen-tables/{id}:preview', path: ['id'], query: ['templateCodes'], success: 200 },
  'codegen-tables.set-status': { method: 'POST', template: '/api/codegen-tables/{id}:set-status', path: ['id'], query: [], success: 200 },
  'codegen-tables.sync-schema': { method: 'POST', template: '/api/codegen-tables/{id}:sync-schema', path: ['id'], query: [], success: 200 },
  'codegen-tables.update': { method: 'PUT', template: '/api/codegen-tables/{id}', path: ['id'], query: [], success: 200 },
  'codegen-templates.create': { method: 'POST', template: '/api/codegen-templates', path: [], query: [], success: 201 },
  'codegen-templates.delete': { method: 'DELETE', template: '/api/codegen-templates', path: [], query: ['ids'], success: 200 },
  'codegen-templates.get': { method: 'GET', template: '/api/codegen-templates/{id}', path: ['id'], query: [], success: 200 },
  'codegen-templates.list': { method: 'POST', template: '/api/codegen-templates:list', path: [], query: [], success: 200 },
  'codegen-templates.set-status': { method: 'POST', template: '/api/codegen-templates/{id}:set-status', path: ['id'], query: [], success: 200 },
  'codegen-templates.update': { method: 'PUT', template: '/api/codegen-templates/{id}', path: ['id'], query: [], success: 200 },
  'codegen-templates.validate': { method: 'POST', template: '/api/codegen-templates:validate', path: [], query: [], success: 200 },
  'condition-hits.get': { method: 'GET', template: '/api/condition-hits/{id}', path: ['id'], query: [], success: 200 },
  'condition-hits.list': { method: 'POST', template: '/api/condition-hits:list', path: [], query: [], success: 200 },
  'configs.create': { method: 'POST', template: '/api/configs', path: [], query: [], success: 201 },
  'configs.delete': { method: 'DELETE', template: '/api/configs', path: [], query: ['ids'], success: 200 },
  'configs.get': { method: 'GET', template: '/api/configs/{id}', path: ['id'], query: [], success: 200 },
  'configs.list': { method: 'POST', template: '/api/configs:list', path: [], query: [], success: 200 },
  'configs.update': { method: 'PUT', template: '/api/configs/{id}', path: ['id'], query: [], success: 200 },
  'constraint-rules.create': { method: 'POST', template: '/api/constraint-rules', path: [], query: [], success: 201 },
  'constraint-rules.delete': { method: 'DELETE', template: '/api/constraint-rules', path: [], query: ['ids'], success: 200 },
  'constraint-rules.get': { method: 'GET', template: '/api/constraint-rules/{id}', path: ['id'], query: [], success: 200 },
  'constraint-rules.list': { method: 'POST', template: '/api/constraint-rules:list', path: [], query: [], success: 200 },
  'constraint-rules.set-status': { method: 'POST', template: '/api/constraint-rules/{id}:set-status', path: ['id'], query: [], success: 200 },
  'constraint-rules.update': { method: 'PUT', template: '/api/constraint-rules/{id}', path: ['id'], query: [], success: 200 },
  'data-scope-dimensions.list': { method: 'GET', template: '/api/data-scope-dimensions', path: [], query: [], success: 200 },
  'data-scope-dimensions.options': { method: 'GET', template: '/api/data-scope-dimensions:options', path: [], query: ['dimension', 'keyword', 'keys'], success: 200 },
  'delegations.create': { method: 'POST', template: '/api/delegations', path: [], query: [], success: 201 },
  'delegations.delete': { method: 'DELETE', template: '/api/delegations', path: [], query: ['ids'], success: 200 },
  'delegations.list': { method: 'POST', template: '/api/delegations:list', path: [], query: [], success: 200 },
  'delegations.revoke': { method: 'POST', template: '/api/delegations/{id}:revoke', path: ['id'], query: [], success: 200 },
  'departments.create': { method: 'POST', template: '/api/departments', path: [], query: [], success: 201 },
  'departments.delete': { method: 'DELETE', template: '/api/departments', path: [], query: ['ids'], success: 200 },
  'departments.get': { method: 'GET', template: '/api/departments/{id}', path: ['id'], query: [], success: 200 },
  'departments.move': { method: 'POST', template: '/api/departments/{id}:move', path: ['id'], query: [], success: 200 },
  'departments.tree': { method: 'GET', template: '/api/departments:tree', path: [], query: ['keyword'], success: 200 },
  'departments.update': { method: 'PUT', template: '/api/departments/{id}', path: ['id'], query: [], success: 200 },
  'dict-items.create': { method: 'POST', template: '/api/dict-items', path: [], query: [], success: 201 },
  'dict-items.delete': { method: 'DELETE', template: '/api/dict-items', path: [], query: ['ids'], success: 200 },
  'dict-items.get': { method: 'GET', template: '/api/dict-items/{id}', path: ['id'], query: [], success: 200 },
  'dict-items.list': { method: 'POST', template: '/api/dict-items:list', path: [], query: [], success: 200 },
  'dict-items.tree': { method: 'GET', template: '/api/dict-items:tree', path: [], query: ['dictId'], success: 200 },
  'dict-items.update': { method: 'PUT', template: '/api/dict-items/{id}', path: ['id'], query: [], success: 200 },
  'dicts.create': { method: 'POST', template: '/api/dicts', path: [], query: [], success: 201 },
  'dicts.delete': { method: 'DELETE', template: '/api/dicts', path: [], query: ['ids'], success: 200 },
  'dicts.get': { method: 'GET', template: '/api/dicts/{id}', path: ['id'], query: [], success: 200 },
  'dicts.list': { method: 'POST', template: '/api/dicts:list', path: [], query: [], success: 200 },
  'dicts.options': { method: 'GET', template: '/api/dicts:options', path: [], query: ['code'], success: 200 },
  'dicts.update': { method: 'PUT', template: '/api/dicts/{id}', path: ['id'], query: [], success: 200 },
  'diff-logs.get': { method: 'GET', template: '/api/diff-logs/{id}', path: ['id'], query: [], success: 200 },
  'diff-logs.list': { method: 'POST', template: '/api/diff-logs:list', path: [], query: [], success: 200 },
  'editions.create': { method: 'POST', template: '/api/editions', path: [], query: [], success: 201 },
  'editions.delete': { method: 'DELETE', template: '/api/editions', path: [], query: ['ids'], success: 200 },
  'editions.get': { method: 'GET', template: '/api/editions/{id}', path: ['id'], query: [], success: 200 },
  'editions.list': { method: 'GET', template: '/api/editions', path: [], query: [], success: 200 },
  'editions.set-permissions': { method: 'POST', template: '/api/editions/{id}:set-permissions', path: ['id'], query: [], success: 200 },
  'editions.update': { method: 'PUT', template: '/api/editions/{id}', path: ['id'], query: [], success: 200 },
  'email-configs.create': { method: 'POST', template: '/api/email-configs', path: [], query: [], success: 201 },
  'email-configs.delete': { method: 'DELETE', template: '/api/email-configs', path: [], query: ['ids'], success: 200 },
  'email-configs.get': { method: 'GET', template: '/api/email-configs/{id}', path: ['id'], query: [], success: 200 },
  'email-configs.list': { method: 'POST', template: '/api/email-configs:list', path: [], query: [], success: 200 },
  'email-configs.set-default': { method: 'POST', template: '/api/email-configs/{id}:set-default', path: ['id'], query: [], success: 200 },
  'email-configs.update': { method: 'PUT', template: '/api/email-configs/{id}', path: ['id'], query: [], success: 200 },
  'emails.cancel': { method: 'POST', template: '/api/emails:cancel', path: [], query: [], success: 200 },
  'emails.delete': { method: 'DELETE', template: '/api/emails', path: [], query: ['ids'], success: 200 },
  'emails.get': { method: 'GET', template: '/api/emails/{id}', path: ['id'], query: [], success: 200 },
  'emails.list': { method: 'POST', template: '/api/emails:list', path: [], query: [], success: 200 },
  'emails.resend': { method: 'POST', template: '/api/emails:resend', path: [], query: [], success: 200 },
  'exception-logs.get': { method: 'GET', template: '/api/exception-logs/{id}', path: ['id'], query: [], success: 200 },
  'exception-logs.list': { method: 'POST', template: '/api/exception-logs:list', path: [], query: [], success: 200 },
  'export-tasks.cancel': { method: 'POST', template: '/api/export-tasks/{id}:cancel', path: ['id'], query: [], success: 200 },
  'export-tasks.delete': { method: 'DELETE', template: '/api/export-tasks', path: [], query: ['ids'], success: 200 },
  'export-tasks.get': { method: 'GET', template: '/api/export-tasks/{id}', path: ['id'], query: [], success: 200 },
  'export-tasks.list': { method: 'POST', template: '/api/export-tasks:list', path: [], query: [], success: 200 },
  'export-tasks.submit': { method: 'POST', template: '/api/export-tasks:submit', path: [], query: [], success: 200 },
  'external-parties.attach-accounts': { method: 'POST', template: '/api/external-parties/{id}:attach-accounts', path: ['id'], query: [], success: 200 },
  'external-parties.categories': { method: 'GET', template: '/api/external-parties:categories', path: [], query: [], success: 200 },
  'external-parties.create': { method: 'POST', template: '/api/external-parties', path: [], query: [], success: 201 },
  'external-parties.delete': { method: 'DELETE', template: '/api/external-parties', path: [], query: ['ids'], success: 200 },
  'external-parties.detach-accounts': { method: 'POST', template: '/api/external-parties/{id}:detach-accounts', path: ['id'], query: [], success: 200 },
  'external-parties.get': { method: 'GET', template: '/api/external-parties/{id}', path: ['id'], query: [], success: 200 },
  'external-parties.list': { method: 'POST', template: '/api/external-parties:list', path: [], query: [], success: 200 },
  'external-parties.set-master': { method: 'POST', template: '/api/external-parties/{id}:set-master', path: ['id'], query: [], success: 200 },
  'external-parties.set-status': { method: 'POST', template: '/api/external-parties:set-status', path: [], query: [], success: 200 },
  'external-parties.update': { method: 'PUT', template: '/api/external-parties/{id}', path: ['id'], query: [], success: 200 },
  'field-security.create': { method: 'POST', template: '/api/field-security', path: [], query: [], success: 201 },
  'field-security.delete': { method: 'DELETE', template: '/api/field-security', path: [], query: ['ids'], success: 200 },
  'field-security.entities': { method: 'GET', template: '/api/field-security:entities', path: [], query: [], success: 200 },
  'field-security.get': { method: 'GET', template: '/api/field-security/{id}', path: ['id'], query: [], success: 200 },
  'field-security.list': { method: 'POST', template: '/api/field-security:list', path: [], query: [], success: 200 },
  'field-security.update': { method: 'PUT', template: '/api/field-security/{id}', path: ['id'], query: [], success: 200 },
  'files.abort-upload': { method: 'POST', template: '/api/files:abort-upload', path: [], query: [], success: 200 },
  'files.complete-upload': { method: 'POST', template: '/api/files:complete-upload', path: [], query: [], success: 200 },
  'files.copy-storage': { method: 'POST', template: '/api/files/{id}:copy-storage', path: ['id'], query: [], success: 200 },
  'files.delete': { method: 'DELETE', template: '/api/files', path: [], query: ['ids'], success: 200 },
  'files.fast-upload': { method: 'POST', template: '/api/files:fast-upload', path: [], query: [], success: 200 },
  'files.get': { method: 'GET', template: '/api/files/{id}', path: ['id'], query: [], success: 200 },
  'files.list': { method: 'POST', template: '/api/files:list', path: [], query: [], success: 200 },
  'files.presign': { method: 'GET', template: '/api/files/{id}:presign', path: ['id'], query: ['expiresInSeconds', 'download'], success: 200 },
  'files.set-primary-storage': { method: 'POST', template: '/api/files/{id}:set-primary-storage', path: ['id'], query: [], success: 200 },
  'files.set-status': { method: 'POST', template: '/api/files:set-status', path: [], query: [], success: 200 },
  'files.set-storage-status': { method: 'POST', template: '/api/files/{id}:set-storage-status', path: ['id'], query: [], success: 200 },
  'files.sign-upload-parts': { method: 'POST', template: '/api/files:sign-upload-parts', path: [], query: [], success: 200 },
  'files.start-upload': { method: 'POST', template: '/api/files:start-upload', path: [], query: [], success: 200 },
  'files.storages': { method: 'GET', template: '/api/files/{id}:storages', path: ['id'], query: [], success: 200 },
  'files.update': { method: 'PUT', template: '/api/files/{id}', path: ['id'], query: [], success: 200 },
  'files.upload-policy': { method: 'GET', template: '/api/files:upload-policy', path: [], query: [], success: 200 },
  'files.upload-session': { method: 'GET', template: '/api/files:upload-session', path: [], query: ['uploadId'], success: 200 },
  'files.verify-storage': { method: 'POST', template: '/api/files/{id}:verify-storage', path: ['id'], query: [], success: 200 },
  'form-options.list': { method: 'GET', template: '/api/form-options', path: [], query: ['source', 'keyword', 'values'], success: 200 },
  'form-templates.create': { method: 'POST', template: '/api/form-templates', path: [], query: [], success: 201 },
  'form-templates.delete': { method: 'DELETE', template: '/api/form-templates', path: [], query: ['ids'], success: 200 },
  'form-templates.get': { method: 'GET', template: '/api/form-templates/{id}', path: ['id'], query: [], success: 200 },
  'form-templates.get-version': { method: 'GET', template: '/api/form-templates/{id}:get-version', path: ['id'], query: ['version'], success: 200 },
  'form-templates.list': { method: 'POST', template: '/api/form-templates:list', path: [], query: [], success: 200 },
  'form-templates.list-option-sources': { method: 'GET', template: '/api/form-templates:list-option-sources', path: [], query: [], success: 200 },
  'form-templates.list-versions': { method: 'GET', template: '/api/form-templates/{id}:list-versions', path: ['id'], query: [], success: 200 },
  'form-templates.publish': { method: 'POST', template: '/api/form-templates/{id}:publish', path: ['id'], query: [], success: 200 },
  'form-templates.set-status': { method: 'POST', template: '/api/form-templates/{id}:set-status', path: ['id'], query: [], success: 200 },
  'form-templates.update': { method: 'PUT', template: '/api/form-templates/{id}', path: ['id'], query: [], success: 200 },
  'impersonation.candidates': { method: 'GET', template: '/api/impersonation:candidates', path: [], query: ['tenantId', 'keyword', 'pageIndex', 'pageSize'], success: 200 },
  'impersonation.start': { method: 'POST', template: '/api/impersonation:start', path: [], query: [], success: 200 },
  'impersonation.stop': { method: 'POST', template: '/api/impersonation:stop', path: [], query: [], success: 200 },
  'import-histories.create': { method: 'POST', template: '/api/import-histories', path: [], query: [], success: 201 },
  'import-histories.recent': { method: 'GET', template: '/api/import-histories:recent', path: [], query: ['pageCode', 'count'], success: 200 },
  'import-tasks.get': { method: 'GET', template: '/api/import-tasks/{id}', path: ['id'], query: [], success: 200 },
  'import-tasks.submit': { method: 'POST', template: '/api/import-tasks:submit', path: [], query: [], success: 200 },
  'inbound-webhooks.get': { method: 'GET', template: '/api/inbound-webhooks/{id}', path: ['id'], query: [], success: 200 },
  'inbound-webhooks.list': { method: 'POST', template: '/api/inbound-webhooks:list', path: [], query: [], success: 200 },
  'inbound-webhooks.replay': { method: 'POST', template: '/api/inbound-webhooks:replay', path: [], query: [], success: 200 },
  'inbox.banners': { method: 'GET', template: '/api/inbox:banners', path: [], query: [], success: 200 },
  'inbox.confirm': { method: 'POST', template: '/api/inbox/{id}:confirm', path: ['id'], query: [], success: 200 },
  'inbox.delete': { method: 'DELETE', template: '/api/inbox', path: [], query: ['ids'], success: 200 },
  'inbox.list': { method: 'POST', template: '/api/inbox:list', path: [], query: [], success: 200 },
  'inbox.mandatory': { method: 'GET', template: '/api/inbox:mandatory', path: [], query: [], success: 200 },
  'inbox.mark-all-read': { method: 'POST', template: '/api/inbox:mark-all-read', path: [], query: [], success: 200 },
  'inbox.mark-popup-shown': { method: 'POST', template: '/api/inbox/{id}:mark-popup-shown', path: ['id'], query: [], success: 200 },
  'inbox.mark-read': { method: 'POST', template: '/api/inbox:mark-read', path: [], query: [], success: 200 },
  'inbox.popups': { method: 'GET', template: '/api/inbox:popups', path: [], query: [], success: 200 },
  'job-runs.list': { method: 'POST', template: '/api/job-runs:list', path: [], query: [], success: 200 },
  'jobs.create': { method: 'POST', template: '/api/jobs', path: [], query: [], success: 201 },
  'jobs.delete': { method: 'DELETE', template: '/api/jobs', path: [], query: ['ids'], success: 200 },
  'jobs.get': { method: 'GET', template: '/api/jobs/{id}', path: ['id'], query: [], success: 200 },
  'jobs.list': { method: 'POST', template: '/api/jobs:list', path: [], query: [], success: 200 },
  'jobs.pause': { method: 'POST', template: '/api/jobs:pause', path: [], query: [], success: 200 },
  'jobs.reschedule': { method: 'POST', template: '/api/jobs/{id}:reschedule', path: ['id'], query: [], success: 200 },
  'jobs.restore': { method: 'POST', template: '/api/jobs:restore', path: [], query: [], success: 200 },
  'jobs.resume': { method: 'POST', template: '/api/jobs:resume', path: [], query: [], success: 200 },
  'jobs.trigger': { method: 'POST', template: '/api/jobs/{id}:trigger', path: ['id'], query: [], success: 200 },
  'jobs.types': { method: 'GET', template: '/api/jobs:types', path: [], query: [], success: 200 },
  'jobs.validate-schedule': { method: 'GET', template: '/api/jobs:validate-schedule', path: [], query: ['expression', 'timeZone', 'count'], success: 200 },
  'knowledge-documents.delete': { method: 'DELETE', template: '/api/knowledge-documents', path: [], query: ['ids'], success: 200 },
  'knowledge-documents.get': { method: 'GET', template: '/api/knowledge-documents/{id}', path: ['id'], query: [], success: 200 },
  'knowledge-documents.ingest': { method: 'POST', template: '/api/knowledge-documents:ingest', path: [], query: [], success: 200 },
  'knowledge-documents.list': { method: 'POST', template: '/api/knowledge-documents:list', path: [], query: [], success: 200 },
  'knowledge-documents.query': { method: 'GET', template: '/api/knowledge-documents:query', path: [], query: ['question', 'top', 'provider', 'answer'], success: 200 },
  'knowledge-documents.reindex': { method: 'POST', template: '/api/knowledge-documents/{id}:reindex', path: ['id'], query: [], success: 200 },
  'knowledge-documents.search': { method: 'GET', template: '/api/knowledge-documents:search', path: [], query: ['question', 'top', 'provider'], success: 200 },
  'login-bans.lift': { method: 'POST', template: '/api/login-bans:lift', path: [], query: [], success: 200 },
  'login-bans.list': { method: 'GET', template: '/api/login-bans', path: [], query: [], success: 200 },
  'login-logs.get': { method: 'GET', template: '/api/login-logs/{id}', path: ['id'], query: [], success: 200 },
  'login-logs.list': { method: 'POST', template: '/api/login-logs:list', path: [], query: [], success: 200 },
  'mcp-servers.create': { method: 'POST', template: '/api/mcp-servers', path: [], query: [], success: 201 },
  'mcp-servers.delete': { method: 'DELETE', template: '/api/mcp-servers', path: [], query: ['ids'], success: 200 },
  'mcp-servers.get': { method: 'GET', template: '/api/mcp-servers/{id}', path: ['id'], query: [], success: 200 },
  'mcp-servers.list': { method: 'POST', template: '/api/mcp-servers:list', path: [], query: [], success: 200 },
  'mcp-servers.set-status': { method: 'POST', template: '/api/mcp-servers/{id}:set-status', path: ['id'], query: [], success: 200 },
  'mcp-servers.sync': { method: 'POST', template: '/api/mcp-servers/{id}:sync', path: ['id'], query: [], success: 200 },
  'mcp-servers.test': { method: 'POST', template: '/api/mcp-servers/{id}:test', path: ['id'], query: [], success: 200 },
  'mcp-servers.update': { method: 'PUT', template: '/api/mcp-servers/{id}', path: ['id'], query: [], success: 200 },
  'mcp-tools.list': { method: 'POST', template: '/api/mcp-tools:list', path: [], query: [], success: 200 },
  'mcp-tools.set-approval': { method: 'POST', template: '/api/mcp-tools:set-approval', path: [], query: [], success: 200 },
  'memberships.create': { method: 'POST', template: '/api/memberships', path: [], query: [], success: 201 },
  'memberships.delete': { method: 'DELETE', template: '/api/memberships', path: [], query: ['ids'], success: 200 },
  'memberships.list': { method: 'POST', template: '/api/memberships:list', path: [], query: [], success: 200 },
  'memberships.update': { method: 'PUT', template: '/api/memberships/{id}', path: ['id'], query: [], success: 200 },
  'menus.create': { method: 'POST', template: '/api/menus', path: [], query: [], success: 201 },
  'menus.delete': { method: 'DELETE', template: '/api/menus', path: [], query: ['ids'], success: 200 },
  'menus.get': { method: 'GET', template: '/api/menus/{id}', path: ['id'], query: [], success: 200 },
  'menus.list': { method: 'GET', template: '/api/menus', path: [], query: [], success: 200 },
  'menus.reset': { method: 'POST', template: '/api/menus/{id}:reset', path: ['id'], query: [], success: 200 },
  'menus.set-status': { method: 'POST', template: '/api/menus/{id}:set-status', path: ['id'], query: [], success: 200 },
  'menus.update': { method: 'PUT', template: '/api/menus/{id}', path: ['id'], query: [], success: 200 },
  'message-templates.create': { method: 'POST', template: '/api/message-templates', path: [], query: [], success: 201 },
  'message-templates.delete': { method: 'DELETE', template: '/api/message-templates', path: [], query: ['ids'], success: 200 },
  'message-templates.get': { method: 'GET', template: '/api/message-templates/{id}', path: ['id'], query: [], success: 200 },
  'message-templates.list': { method: 'POST', template: '/api/message-templates:list', path: [], query: [], success: 200 },
  'message-templates.update': { method: 'PUT', template: '/api/message-templates/{id}', path: ['id'], query: [], success: 200 },
  'migrations.get': { method: 'GET', template: '/api/migrations/{id}', path: ['id'], query: ['database'], success: 200 },
  'migrations.list': { method: 'POST', template: '/api/migrations:list', path: [], query: [], success: 200 },
  'my-activity.summary': { method: 'GET', template: '/api/my-activity:summary', path: [], query: ['timeZone'], success: 200 },
  'my-api-credentials.create': { method: 'POST', template: '/api/my-api-credentials', path: [], query: [], success: 201 },
  'my-api-credentials.delete': { method: 'DELETE', template: '/api/my-api-credentials', path: [], query: ['ids'], success: 200 },
  'my-api-credentials.list': { method: 'GET', template: '/api/my-api-credentials', path: [], query: [], success: 200 },
  'my-api-credentials.rotate-secret': { method: 'POST', template: '/api/my-api-credentials/{id}:rotate-secret', path: ['id'], query: [], success: 200 },
  'my-api-credentials.settings': { method: 'GET', template: '/api/my-api-credentials:settings', path: [], query: [], success: 200 },
  'my-api-credentials.update': { method: 'PUT', template: '/api/my-api-credentials/{id}', path: ['id'], query: [], success: 200 },
  'my-api-credentials.update-settings': { method: 'POST', template: '/api/my-api-credentials:update-settings', path: [], query: [], success: 200 },
  'my-login-logs.list': { method: 'GET', template: '/api/my-login-logs', path: [], query: ['page', 'pageSize'], success: 200 },
  'my-oauth-apps.create': { method: 'POST', template: '/api/my-oauth-apps', path: [], query: [], success: 201 },
  'my-oauth-apps.delete': { method: 'DELETE', template: '/api/my-oauth-apps', path: [], query: ['ids'], success: 200 },
  'my-oauth-apps.get': { method: 'GET', template: '/api/my-oauth-apps/{id}', path: ['id'], query: [], success: 200 },
  'my-oauth-apps.list': { method: 'GET', template: '/api/my-oauth-apps', path: [], query: [], success: 200 },
  'my-oauth-apps.reset-secret': { method: 'POST', template: '/api/my-oauth-apps/{id}:reset-secret', path: ['id'], query: [], success: 200 },
  'my-oauth-apps.update': { method: 'PUT', template: '/api/my-oauth-apps/{id}', path: ['id'], query: [], success: 200 },
  'my-passkeys.begin-create': { method: 'POST', template: '/api/my-passkeys:begin-create', path: [], query: [], success: 200 },
  'my-passkeys.create': { method: 'POST', template: '/api/my-passkeys', path: [], query: [], success: 201 },
  'my-passkeys.delete': { method: 'DELETE', template: '/api/my-passkeys', path: [], query: ['ids'], success: 200 },
  'my-passkeys.list': { method: 'GET', template: '/api/my-passkeys', path: [], query: [], success: 200 },
  'my-passkeys.update': { method: 'PUT', template: '/api/my-passkeys/{id}', path: ['id'], query: [], success: 200 },
  'my-trusted-devices.delete': { method: 'DELETE', template: '/api/my-trusted-devices', path: [], query: ['ids'], success: 200 },
  'my-trusted-devices.list': { method: 'GET', template: '/api/my-trusted-devices', path: [], query: [], success: 200 },
  'my-webhook-subscriptions.create': { method: 'POST', template: '/api/my-webhook-subscriptions', path: [], query: [], success: 201 },
  'my-webhook-subscriptions.delete': { method: 'DELETE', template: '/api/my-webhook-subscriptions', path: [], query: ['ids'], success: 200 },
  'my-webhook-subscriptions.get': { method: 'GET', template: '/api/my-webhook-subscriptions/{id}', path: ['id'], query: [], success: 200 },
  'my-webhook-subscriptions.list': { method: 'GET', template: '/api/my-webhook-subscriptions', path: [], query: [], success: 200 },
  'my-webhook-subscriptions.reset-secret': { method: 'POST', template: '/api/my-webhook-subscriptions/{id}:reset-secret', path: ['id'], query: [], success: 200 },
  'my-webhook-subscriptions.set-status': { method: 'POST', template: '/api/my-webhook-subscriptions/{id}:set-status', path: ['id'], query: [], success: 200 },
  'my-webhook-subscriptions.update': { method: 'PUT', template: '/api/my-webhook-subscriptions/{id}', path: ['id'], query: [], success: 200 },
  'my-workflow-delegations.create': { method: 'POST', template: '/api/my-workflow-delegations', path: [], query: [], success: 201 },
  'my-workflow-delegations.delete': { method: 'DELETE', template: '/api/my-workflow-delegations', path: [], query: ['ids'], success: 200 },
  'my-workflow-delegations.list': { method: 'GET', template: '/api/my-workflow-delegations', path: [], query: [], success: 200 },
  'my-workflow-delegations.update': { method: 'PUT', template: '/api/my-workflow-delegations/{id}', path: ['id'], query: [], success: 200 },
  'my-workflow-opinions.create': { method: 'POST', template: '/api/my-workflow-opinions', path: [], query: [], success: 201 },
  'my-workflow-opinions.delete': { method: 'DELETE', template: '/api/my-workflow-opinions', path: [], query: ['ids'], success: 200 },
  'my-workflow-opinions.list': { method: 'GET', template: '/api/my-workflow-opinions', path: [], query: [], success: 200 },
  'my-workflow-opinions.update': { method: 'PUT', template: '/api/my-workflow-opinions/{id}', path: ['id'], query: [], success: 200 },
  'notifications.create': { method: 'POST', template: '/api/notifications', path: [], query: [], success: 201 },
  'notifications.delete': { method: 'DELETE', template: '/api/notifications', path: [], query: ['ids'], success: 200 },
  'notifications.get': { method: 'GET', template: '/api/notifications/{id}', path: ['id'], query: [], success: 200 },
  'notifications.list': { method: 'POST', template: '/api/notifications:list', path: [], query: [], success: 200 },
  'notifications.publish': { method: 'POST', template: '/api/notifications/{id}:publish', path: ['id'], query: [], success: 200 },
  'notifications.read-stats': { method: 'GET', template: '/api/notifications/{id}:read-stats', path: ['id'], query: [], success: 200 },
  'notifications.recipients': { method: 'POST', template: '/api/notifications/{id}:recipients', path: ['id'], query: [], success: 200 },
  'notifications.redeliver': { method: 'POST', template: '/api/notifications/{id}:redeliver', path: ['id'], query: [], success: 200 },
  'notifications.remind': { method: 'POST', template: '/api/notifications/{id}:remind', path: ['id'], query: [], success: 200 },
  'notifications.tenant-deliveries': { method: 'POST', template: '/api/notifications/{id}:tenant-deliveries', path: ['id'], query: [], success: 200 },
  'notifications.update': { method: 'PUT', template: '/api/notifications/{id}', path: ['id'], query: [], success: 200 },
  'numbering-rules.allocations': { method: 'POST', template: '/api/numbering-rules/{id}:allocations', path: ['id'], query: [], success: 200 },
  'numbering-rules.create': { method: 'POST', template: '/api/numbering-rules', path: [], query: [], success: 201 },
  'numbering-rules.delete': { method: 'DELETE', template: '/api/numbering-rules', path: [], query: ['ids'], success: 200 },
  'numbering-rules.generate': { method: 'POST', template: '/api/numbering-rules:generate', path: [], query: [], success: 200 },
  'numbering-rules.get': { method: 'GET', template: '/api/numbering-rules/{id}', path: ['id'], query: [], success: 200 },
  'numbering-rules.list': { method: 'POST', template: '/api/numbering-rules:list', path: [], query: [], success: 200 },
  'numbering-rules.preview': { method: 'GET', template: '/api/numbering-rules:preview', path: [], query: ['prefix', 'separator', 'dateFormat', 'serialLength', 'resetCycle', 'timeZoneId', 'startValue', 'count'], success: 200 },
  'numbering-rules.reset': { method: 'POST', template: '/api/numbering-rules/{id}:reset', path: ['id'], query: [], success: 200 },
  'numbering-rules.update': { method: 'PUT', template: '/api/numbering-rules/{id}', path: ['id'], query: [], success: 200 },
  'oauth-apps.create': { method: 'POST', template: '/api/oauth-apps', path: [], query: [], success: 201 },
  'oauth-apps.delete': { method: 'DELETE', template: '/api/oauth-apps', path: [], query: ['ids'], success: 200 },
  'oauth-apps.get': { method: 'GET', template: '/api/oauth-apps/{id}', path: ['id'], query: [], success: 200 },
  'oauth-apps.list': { method: 'POST', template: '/api/oauth-apps:list', path: [], query: [], success: 200 },
  'oauth-apps.reset-secret': { method: 'POST', template: '/api/oauth-apps/{id}:reset-secret', path: ['id'], query: [], success: 200 },
  'oauth-apps.update': { method: 'PUT', template: '/api/oauth-apps/{id}', path: ['id'], query: [], success: 200 },
  'oauth-consents.approve': { method: 'POST', template: '/api/oauth-consents:approve', path: [], query: [], success: 200 },
  'oauth-consents.deny': { method: 'POST', template: '/api/oauth-consents:deny', path: [], query: [], success: 200 },
  'oauth-consents.list': { method: 'GET', template: '/api/oauth-consents', path: [], query: [], success: 200 },
  'oauth-consents.resolve': { method: 'GET', template: '/api/oauth-consents:resolve', path: [], query: ['responseType', 'clientId', 'redirectUri', 'scope', 'state', 'codeChallenge', 'codeChallengeMethod', 'nonce'], success: 200 },
  'oauth-consents.revoke': { method: 'POST', template: '/api/oauth-consents:revoke', path: [], query: [], success: 200 },
  'oauth-signing-keys.list': { method: 'GET', template: '/api/oauth-signing-keys', path: [], query: [], success: 200 },
  'oauth-signing-keys.retire': { method: 'POST', template: '/api/oauth-signing-keys/{id}:retire', path: ['id'], query: [], success: 200 },
  'oauth-signing-keys.rotate': { method: 'POST', template: '/api/oauth-signing-keys:rotate', path: [], query: [], success: 200 },
  'open-api-logs.get': { method: 'GET', template: '/api/open-api-logs/{id}', path: ['id'], query: [], success: 200 },
  'open-api-logs.list': { method: 'POST', template: '/api/open-api-logs:list', path: [], query: [], success: 200 },
  'open.echo': { method: 'POST', template: '/api/open:echo', path: [], query: [], success: 200 },
  'open.ping': { method: 'GET', template: '/api/open:ping', path: [], query: [], success: 200 },
  'operation-logs.get': { method: 'GET', template: '/api/operation-logs/{id}', path: ['id'], query: [], success: 200 },
  'operation-logs.list': { method: 'POST', template: '/api/operation-logs:list', path: [], query: [], success: 200 },
  'outbound-call-logs.get': { method: 'GET', template: '/api/outbound-call-logs/{id}', path: ['id'], query: [], success: 200 },
  'outbound-call-logs.list': { method: 'POST', template: '/api/outbound-call-logs:list', path: [], query: [], success: 200 },
  'permission-change-logs.get': { method: 'GET', template: '/api/permission-change-logs/{id}', path: ['id'], query: [], success: 200 },
  'permission-change-logs.list': { method: 'POST', template: '/api/permission-change-logs:list', path: [], query: [], success: 200 },
  'permission-conditions.attributes': { method: 'GET', template: '/api/permission-conditions:attributes', path: [], query: [], success: 200 },
  'permission-conditions.batch-trial': { method: 'GET', template: '/api/permission-conditions:batch-trial', path: [], query: ['subjectKind', 'subjectId', 'permission', 'ip', 'time', 'userAgent', 'path', 'method'], success: 200 },
  'permission-conditions.create': { method: 'POST', template: '/api/permission-conditions', path: [], query: [], success: 201 },
  'permission-conditions.delete': { method: 'DELETE', template: '/api/permission-conditions', path: [], query: ['ids'], success: 200 },
  'permission-conditions.inventory': { method: 'GET', template: '/api/permission-conditions:inventory', path: [], query: [], success: 200 },
  'permission-conditions.list': { method: 'GET', template: '/api/permission-conditions', path: [], query: ['subjectKind', 'subjectId'], success: 200 },
  'permission-conditions.trial': { method: 'GET', template: '/api/permission-conditions:trial', path: [], query: ['userId', 'permission', 'ip', 'time', 'userAgent', 'path', 'method', 'isImpersonating'], success: 200 },
  'permission-conditions.update': { method: 'PUT', template: '/api/permission-conditions/{id}', path: ['id'], query: [], success: 200 },
  'permission-requests.candidates': { method: 'GET', template: '/api/permission-requests:candidates', path: [], query: [], success: 200 },
  'permission-requests.create': { method: 'POST', template: '/api/permission-requests', path: [], query: [], success: 201 },
  'permission-requests.get': { method: 'GET', template: '/api/permission-requests/{id}', path: ['id'], query: [], success: 200 },
  'permission-requests.list': { method: 'POST', template: '/api/permission-requests:list', path: [], query: [], success: 200 },
  'permission-requests.set-status': { method: 'POST', template: '/api/permission-requests:set-status', path: [], query: [], success: 200 },
  'permission-requests.update': { method: 'PUT', template: '/api/permission-requests/{id}', path: ['id'], query: [], success: 200 },
  'permission-requests.withdraw': { method: 'POST', template: '/api/permission-requests:withdraw', path: [], query: [], success: 200 },
  'permissions.list': { method: 'GET', template: '/api/permissions', path: [], query: ['side'], success: 200 },
  'plugin-approvals.start': { method: 'POST', template: '/api/plugin-approvals:start', path: [], query: [], success: 200 },
  'plugin-approvals.withdraw': { method: 'POST', template: '/api/plugin-approvals:withdraw', path: [], query: [], success: 200 },
  'plugin-views.list': { method: 'GET', template: '/api/plugin-views', path: [], query: [], success: 200 },
  'plugins.delete': { method: 'DELETE', template: '/api/plugins', path: [], query: ['ids'], success: 200 },
  'plugins.delete-preview': { method: 'GET', template: '/api/plugins/{id}:delete-preview', path: ['id'], query: [], success: 200 },
  'plugins.disable': { method: 'POST', template: '/api/plugins:disable', path: [], query: [], success: 200 },
  'plugins.enable': { method: 'POST', template: '/api/plugins:enable', path: [], query: [], success: 200 },
  'plugins.get': { method: 'GET', template: '/api/plugins/{id}', path: ['id'], query: [], success: 200 },
  'plugins.grant': { method: 'POST', template: '/api/plugins/{id}:grant', path: ['id'], query: [], success: 200 },
  'plugins.inspect': { method: 'GET', template: '/api/plugins:inspect', path: [], query: ['fileId', 'pluginId'], success: 200 },
  'plugins.install': { method: 'POST', template: '/api/plugins:install', path: [], query: [], success: 200 },
  'plugins.list': { method: 'POST', template: '/api/plugins:list', path: [], query: [], success: 200 },
  'plugins.rollback': { method: 'POST', template: '/api/plugins/{id}:rollback', path: ['id'], query: [], success: 200 },
  'plugins.status': { method: 'GET', template: '/api/plugins/{id}:status', path: ['id'], query: [], success: 200 },
  'plugins.upgrade': { method: 'POST', template: '/api/plugins/{id}:upgrade', path: ['id'], query: [], success: 200 },
  'policies.attributes': { method: 'GET', template: '/api/policies:attributes', path: [], query: [], success: 200 },
  'policies.create': { method: 'POST', template: '/api/policies', path: [], query: [], success: 201 },
  'policies.delete': { method: 'DELETE', template: '/api/policies', path: [], query: ['ids'], success: 200 },
  'policies.get': { method: 'GET', template: '/api/policies/{id}', path: ['id'], query: [], success: 200 },
  'policies.list': { method: 'POST', template: '/api/policies:list', path: [], query: [], success: 200 },
  'policies.set-action': { method: 'POST', template: '/api/policies/{id}:set-action', path: ['id'], query: [], success: 200 },
  'policies.set-status': { method: 'POST', template: '/api/policies/{id}:set-status', path: ['id'], query: [], success: 200 },
  'policies.templates': { method: 'GET', template: '/api/policies:templates', path: [], query: [], success: 200 },
  'policies.trial': { method: 'POST', template: '/api/policies:trial', path: [], query: [], success: 200 },
  'policies.update': { method: 'PUT', template: '/api/policies/{id}', path: ['id'], query: [], success: 200 },
  'positions.create': { method: 'POST', template: '/api/positions', path: [], query: [], success: 201 },
  'positions.delete': { method: 'DELETE', template: '/api/positions', path: [], query: ['ids'], success: 200 },
  'positions.get': { method: 'GET', template: '/api/positions/{id}', path: ['id'], query: [], success: 200 },
  'positions.list': { method: 'POST', template: '/api/positions:list', path: [], query: [], success: 200 },
  'positions.update': { method: 'PUT', template: '/api/positions/{id}', path: ['id'], query: [], success: 200 },
  'print-data-sources.list': { method: 'GET', template: '/api/print-data-sources', path: [], query: [], success: 200 },
  'print-templates.create': { method: 'POST', template: '/api/print-templates', path: [], query: [], success: 201 },
  'print-templates.delete': { method: 'DELETE', template: '/api/print-templates', path: [], query: ['ids'], success: 200 },
  'print-templates.get': { method: 'GET', template: '/api/print-templates/{id}', path: ['id'], query: [], success: 200 },
  'print-templates.list': { method: 'POST', template: '/api/print-templates:list', path: [], query: [], success: 200 },
  'print-templates.resolve': { method: 'GET', template: '/api/print-templates:resolve', path: [], query: ['templateCode', 'scope'], success: 200 },
  'print-templates.set-status': { method: 'POST', template: '/api/print-templates/{id}:set-status', path: ['id'], query: [], success: 200 },
  'print-templates.update': { method: 'PUT', template: '/api/print-templates/{id}', path: ['id'], query: [], success: 200 },
  'profile.begin-external-bind': { method: 'POST', template: '/api/profile:begin-external-bind', path: [], query: [], success: 200 },
  'profile.change-contact': { method: 'POST', template: '/api/profile:change-contact', path: [], query: [], success: 200 },
  'profile.change-password': { method: 'POST', template: '/api/profile:change-password', path: [], query: [], success: 200 },
  'profile.change-username': { method: 'POST', template: '/api/profile:change-username', path: [], query: [], success: 200 },
  'profile.deactivate-account': { method: 'POST', template: '/api/profile:deactivate-account', path: [], query: [], success: 200 },
  'profile.delete-account': { method: 'POST', template: '/api/profile:delete-account', path: [], query: [], success: 200 },
  'profile.disable-two-factor': { method: 'POST', template: '/api/profile:disable-two-factor', path: [], query: [], success: 200 },
  'profile.enable-two-factor': { method: 'POST', template: '/api/profile:enable-two-factor', path: [], query: [], success: 200 },
  'profile.external-logins': { method: 'GET', template: '/api/profile:external-logins', path: [], query: [], success: 200 },
  'profile.generate-recovery-codes': { method: 'POST', template: '/api/profile:generate-recovery-codes', path: [], query: [], success: 200 },
  'profile.get': { method: 'GET', template: '/api/profile', path: [], query: [], success: 200 },
  'profile.link-external': { method: 'POST', template: '/api/profile:link-external', path: [], query: [], success: 200 },
  'profile.login-ip-allow-list': { method: 'GET', template: '/api/profile:login-ip-allow-list', path: [], query: [], success: 200 },
  'profile.notification-preference': { method: 'GET', template: '/api/profile:notification-preference', path: [], query: [], success: 200 },
  'profile.remove-avatar': { method: 'POST', template: '/api/profile:remove-avatar', path: [], query: [], success: 200 },
  'profile.revoke-other-sessions': { method: 'POST', template: '/api/profile:revoke-other-sessions', path: [], query: [], success: 200 },
  'profile.revoke-session': { method: 'POST', template: '/api/profile:revoke-session', path: [], query: [], success: 200 },
  'profile.secure-account': { method: 'POST', template: '/api/profile:secure-account', path: [], query: [], success: 200 },
  'profile.send-change-contact-code': { method: 'POST', template: '/api/profile:send-change-contact-code', path: [], query: [], success: 200 },
  'profile.send-two-factor-code': { method: 'POST', template: '/api/profile:send-two-factor-code', path: [], query: [], success: 200 },
  'profile.send-verification-code': { method: 'POST', template: '/api/profile:send-verification-code', path: [], query: [], success: 200 },
  'profile.sessions': { method: 'GET', template: '/api/profile:sessions', path: [], query: [], success: 200 },
  'profile.setup-totp': { method: 'POST', template: '/api/profile:setup-totp', path: [], query: [], success: 200 },
  'profile.unlink-external': { method: 'POST', template: '/api/profile:unlink-external', path: [], query: [], success: 200 },
  'profile.update': { method: 'PUT', template: '/api/profile', path: [], query: [], success: 200 },
  'profile.update-login-ip-allow-list': { method: 'POST', template: '/api/profile:update-login-ip-allow-list', path: [], query: [], success: 200 },
  'profile.update-notification-preference': { method: 'POST', template: '/api/profile:update-notification-preference', path: [], query: [], success: 200 },
  'profile.verify-contact': { method: 'POST', template: '/api/profile:verify-contact', path: [], query: [], success: 200 },
  'report-dataset-rows.list': { method: 'POST', template: '/api/report-dataset-rows:list', path: [], query: [], success: 200 },
  'report-datasets.list': { method: 'GET', template: '/api/report-datasets', path: [], query: [], success: 200 },
  'report-datasets.query': { method: 'POST', template: '/api/report-datasets:query', path: [], query: [], success: 200 },
  'reports.browse': { method: 'GET', template: '/api/reports:browse', path: [], query: ['categoryCode', 'bodyType'], success: 200 },
  'reports.create': { method: 'POST', template: '/api/reports', path: [], query: [], success: 201 },
  'reports.delete': { method: 'DELETE', template: '/api/reports', path: [], query: ['ids'], success: 200 },
  'reports.get': { method: 'GET', template: '/api/reports/{id}', path: ['id'], query: [], success: 200 },
  'reports.list': { method: 'POST', template: '/api/reports:list', path: [], query: [], success: 200 },
  'reports.list-versions': { method: 'GET', template: '/api/reports/{id}:list-versions', path: ['id'], query: [], success: 200 },
  'reports.publish': { method: 'POST', template: '/api/reports/{id}:publish', path: ['id'], query: [], success: 200 },
  'reports.resolve': { method: 'GET', template: '/api/reports:resolve', path: [], query: ['reportCode', 'scope'], success: 200 },
  'reports.restore-version': { method: 'POST', template: '/api/reports/{id}:restore-version', path: ['id'], query: [], success: 200 },
  'reports.set-status': { method: 'POST', template: '/api/reports/{id}:set-status', path: ['id'], query: [], success: 200 },
  'reports.update': { method: 'PUT', template: '/api/reports/{id}', path: ['id'], query: [], success: 200 },
  'roles.assign': { method: 'POST', template: '/api/roles/{id}:assign', path: ['id'], query: [], success: 200 },
  'roles.by-user': { method: 'GET', template: '/api/roles:by-user', path: [], query: ['userId'], success: 200 },
  'roles.create': { method: 'POST', template: '/api/roles', path: [], query: [], success: 201 },
  'roles.delete': { method: 'DELETE', template: '/api/roles', path: [], query: ['ids'], success: 200 },
  'roles.deny': { method: 'POST', template: '/api/roles/{id}:deny', path: ['id'], query: [], success: 200 },
  'roles.get': { method: 'GET', template: '/api/roles/{id}', path: ['id'], query: [], success: 200 },
  'roles.grant': { method: 'POST', template: '/api/roles/{id}:grant', path: ['id'], query: [], success: 200 },
  'roles.hierarchy': { method: 'GET', template: '/api/roles/{id}:hierarchy', path: ['id'], query: [], success: 200 },
  'roles.list': { method: 'POST', template: '/api/roles:list', path: [], query: [], success: 200 },
  'roles.members': { method: 'GET', template: '/api/roles/{id}:members', path: ['id'], query: [], success: 200 },
  'roles.revoke': { method: 'POST', template: '/api/roles/{id}:revoke', path: ['id'], query: [], success: 200 },
  'roles.set-parents': { method: 'POST', template: '/api/roles/{id}:set-parents', path: ['id'], query: [], success: 200 },
  'roles.unassign': { method: 'POST', template: '/api/roles/{id}:unassign', path: ['id'], query: [], success: 200 },
  'roles.update': { method: 'PUT', template: '/api/roles/{id}', path: ['id'], query: [], success: 200 },
  'roles.update-member': { method: 'POST', template: '/api/roles/{id}:update-member', path: ['id'], query: [], success: 200 },
  'server.get': { method: 'GET', template: '/api/server', path: [], query: [], success: 200 },
  'server.packages': { method: 'GET', template: '/api/server:packages', path: [], query: [], success: 200 },
  'session-roles.get': { method: 'GET', template: '/api/session-roles/{id}', path: ['id'], query: [], success: 200 },
  'session-roles.list': { method: 'POST', template: '/api/session-roles:list', path: [], query: [], success: 200 },
  'sessions.list': { method: 'POST', template: '/api/sessions:list', path: [], query: [], success: 200 },
  'sessions.revoke': { method: 'POST', template: '/api/sessions:revoke', path: [], query: [], success: 200 },
  'sessions.summary': { method: 'GET', template: '/api/sessions:summary', path: [], query: [], success: 200 },
  'site.get': { method: 'GET', template: '/api/site', path: [], query: [], success: 200 },
  'site.resolve': { method: 'GET', template: '/api/site:resolve', path: [], query: ['host'], success: 200 },
  'site.update': { method: 'PUT', template: '/api/site', path: [], query: [], success: 200 },
  'sms-configs.create': { method: 'POST', template: '/api/sms-configs', path: [], query: [], success: 201 },
  'sms-configs.delete': { method: 'DELETE', template: '/api/sms-configs', path: [], query: ['ids'], success: 200 },
  'sms-configs.get': { method: 'GET', template: '/api/sms-configs/{id}', path: ['id'], query: [], success: 200 },
  'sms-configs.list': { method: 'POST', template: '/api/sms-configs:list', path: [], query: [], success: 200 },
  'sms-configs.set-default': { method: 'POST', template: '/api/sms-configs/{id}:set-default', path: ['id'], query: [], success: 200 },
  'sms-configs.update': { method: 'PUT', template: '/api/sms-configs/{id}', path: ['id'], query: [], success: 200 },
  'sms.cancel': { method: 'POST', template: '/api/sms:cancel', path: [], query: [], success: 200 },
  'sms.delete': { method: 'DELETE', template: '/api/sms', path: [], query: ['ids'], success: 200 },
  'sms.get': { method: 'GET', template: '/api/sms/{id}', path: ['id'], query: [], success: 200 },
  'sms.list': { method: 'POST', template: '/api/sms:list', path: [], query: [], success: 200 },
  'sms.resend': { method: 'POST', template: '/api/sms:resend', path: [], query: [], success: 200 },
  'step-up-rules.create': { method: 'POST', template: '/api/step-up-rules', path: [], query: [], success: 201 },
  'step-up-rules.delete': { method: 'DELETE', template: '/api/step-up-rules', path: [], query: ['ids'], success: 200 },
  'step-up-rules.list': { method: 'POST', template: '/api/step-up-rules:list', path: [], query: [], success: 200 },
  'step-up-rules.operations': { method: 'GET', template: '/api/step-up-rules:operations', path: [], query: [], success: 200 },
  'step-up-rules.update': { method: 'PUT', template: '/api/step-up-rules/{id}', path: ['id'], query: [], success: 200 },
  'storage-configs.create': { method: 'POST', template: '/api/storage-configs', path: [], query: [], success: 201 },
  'storage-configs.delete': { method: 'DELETE', template: '/api/storage-configs', path: [], query: ['ids'], success: 200 },
  'storage-configs.get': { method: 'GET', template: '/api/storage-configs/{id}', path: ['id'], query: [], success: 200 },
  'storage-configs.list': { method: 'POST', template: '/api/storage-configs:list', path: [], query: [], success: 200 },
  'storage-configs.set-default': { method: 'POST', template: '/api/storage-configs/{id}:set-default', path: ['id'], query: [], success: 200 },
  'storage-configs.set-status': { method: 'POST', template: '/api/storage-configs/{id}:set-status', path: ['id'], query: [], success: 200 },
  'storage-configs.update': { method: 'PUT', template: '/api/storage-configs/{id}', path: ['id'], query: [], success: 200 },
  'sub-accounts.create': { method: 'POST', template: '/api/sub-accounts', path: [], query: [], success: 201 },
  'sub-accounts.get': { method: 'GET', template: '/api/sub-accounts/{id}', path: ['id'], query: [], success: 200 },
  'sub-accounts.grantable-permissions': { method: 'GET', template: '/api/sub-accounts:grantable-permissions', path: [], query: [], success: 200 },
  'sub-accounts.list': { method: 'POST', template: '/api/sub-accounts:list', path: [], query: [], success: 200 },
  'sub-accounts.reset-password': { method: 'POST', template: '/api/sub-accounts/{id}:reset-password', path: ['id'], query: [], success: 200 },
  'sub-accounts.reset-two-factor': { method: 'POST', template: '/api/sub-accounts/{id}:reset-two-factor', path: ['id'], query: [], success: 200 },
  'sub-accounts.set-status': { method: 'POST', template: '/api/sub-accounts/{id}:set-status', path: ['id'], query: [], success: 200 },
  'sub-accounts.update': { method: 'PUT', template: '/api/sub-accounts/{id}', path: ['id'], query: [], success: 200 },
  'subscription.get': { method: 'GET', template: '/api/subscription', path: [], query: [], success: 200 },
  'tasks.add-assignees': { method: 'POST', template: '/api/tasks/{id}:add-assignees', path: ['id'], query: [], success: 200 },
  'tasks.approve': { method: 'POST', template: '/api/tasks:approve', path: [], query: [], success: 200 },
  'tasks.complete': { method: 'POST', template: '/api/tasks/{id}:complete', path: ['id'], query: [], success: 200 },
  'tasks.list': { method: 'POST', template: '/api/tasks:list', path: [], query: [], success: 200 },
  'tasks.remove-assignees': { method: 'POST', template: '/api/tasks/{id}:remove-assignees', path: ['id'], query: [], success: 200 },
  'tasks.resubmit': { method: 'POST', template: '/api/tasks/{id}:resubmit', path: ['id'], query: [], success: 200 },
  'tasks.return': { method: 'POST', template: '/api/tasks/{id}:return', path: ['id'], query: [], success: 200 },
  'tasks.transfer': { method: 'POST', template: '/api/tasks/{id}:transfer', path: ['id'], query: [], success: 200 },
  'telegram-bots.create': { method: 'POST', template: '/api/telegram-bots', path: [], query: [], success: 201 },
  'telegram-bots.delete': { method: 'DELETE', template: '/api/telegram-bots', path: [], query: ['ids'], success: 200 },
  'telegram-bots.get': { method: 'GET', template: '/api/telegram-bots/{id}', path: ['id'], query: [], success: 200 },
  'telegram-bots.list': { method: 'POST', template: '/api/telegram-bots:list', path: [], query: [], success: 200 },
  'telegram-bots.options': { method: 'GET', template: '/api/telegram-bots:options', path: [], query: [], success: 200 },
  'telegram-bots.update': { method: 'PUT', template: '/api/telegram-bots/{id}', path: ['id'], query: [], success: 200 },
  'telegram-chat-bindings.confirm': { method: 'POST', template: '/api/telegram-chat-bindings:confirm', path: [], query: [], success: 200 },
  'telegram-chat-bindings.create': { method: 'POST', template: '/api/telegram-chat-bindings', path: [], query: [], success: 201 },
  'telegram-chat-bindings.delete': { method: 'DELETE', template: '/api/telegram-chat-bindings', path: [], query: ['ids'], success: 200 },
  'telegram-chat-bindings.list': { method: 'POST', template: '/api/telegram-chat-bindings:list', path: [], query: [], success: 200 },
  'telegram-chat-bindings.options': { method: 'GET', template: '/api/telegram-chat-bindings:options', path: [], query: [], success: 200 },
  'telegram-chat-bindings.owners': { method: 'GET', template: '/api/telegram-chat-bindings:owners', path: [], query: ['ownerKind', 'keyword', 'keys'], success: 200 },
  'telegram-relay-rules.create': { method: 'POST', template: '/api/telegram-relay-rules', path: [], query: [], success: 201 },
  'telegram-relay-rules.delete': { method: 'DELETE', template: '/api/telegram-relay-rules', path: [], query: ['ids'], success: 200 },
  'telegram-relay-rules.get': { method: 'GET', template: '/api/telegram-relay-rules/{id}', path: ['id'], query: [], success: 200 },
  'telegram-relay-rules.list': { method: 'POST', template: '/api/telegram-relay-rules:list', path: [], query: [], success: 200 },
  'telegram-relay-rules.options': { method: 'GET', template: '/api/telegram-relay-rules:options', path: [], query: [], success: 200 },
  'telegram-relay-rules.update': { method: 'PUT', template: '/api/telegram-relay-rules/{id}', path: ['id'], query: [], success: 200 },
  'tenant-members.create': { method: 'POST', template: '/api/tenant-members', path: [], query: [], success: 201 },
  'tenant-members.delete': { method: 'DELETE', template: '/api/tenant-members', path: [], query: ['ids'], success: 200 },
  'tenant-members.list': { method: 'GET', template: '/api/tenant-members', path: [], query: ['tenantId'], success: 200 },
  'tenants.change-edition': { method: 'POST', template: '/api/tenants/{id}:change-edition', path: ['id'], query: [], success: 200 },
  'tenants.configure-database': { method: 'POST', template: '/api/tenants/{id}:configure-database', path: ['id'], query: [], success: 200 },
  'tenants.create': { method: 'POST', template: '/api/tenants', path: [], query: [], success: 201 },
  'tenants.delete': { method: 'DELETE', template: '/api/tenants', path: [], query: ['ids'], success: 200 },
  'tenants.get': { method: 'GET', template: '/api/tenants/{id}', path: ['id'], query: [], success: 200 },
  'tenants.initialize-admin': { method: 'POST', template: '/api/tenants/{id}:initialize-admin', path: ['id'], query: [], success: 200 },
  'tenants.initialize-database': { method: 'POST', template: '/api/tenants/{id}:initialize-database', path: ['id'], query: [], success: 200 },
  'tenants.list': { method: 'POST', template: '/api/tenants:list', path: [], query: [], success: 200 },
  'tenants.mine': { method: 'GET', template: '/api/tenants:mine', path: [], query: [], success: 200 },
  'tenants.quotas': { method: 'GET', template: '/api/tenants:quotas', path: [], query: ['overOnly'], success: 200 },
  'tenants.resume': { method: 'POST', template: '/api/tenants:resume', path: [], query: [], success: 200 },
  'tenants.suspend': { method: 'POST', template: '/api/tenants:suspend', path: [], query: [], success: 200 },
  'tenants.transfer-owner': { method: 'POST', template: '/api/tenants/{id}:transfer-owner', path: ['id'], query: [], success: 200 },
  'tenants.update': { method: 'PUT', template: '/api/tenants/{id}', path: ['id'], query: [], success: 200 },
  'traces.timeline': { method: 'GET', template: '/api/traces:timeline', path: [], query: ['dimension', 'value', 'from', 'to', 'logTypes', 'maxPerType'], success: 200 },
  'user-data-scopes.get': { method: 'GET', template: '/api/user-data-scopes', path: [], query: ['userId'], success: 200 },
  'user-data-scopes.set': { method: 'POST', template: '/api/user-data-scopes:set', path: [], query: [], success: 200 },
  'user-grants.deny': { method: 'POST', template: '/api/user-grants:deny', path: [], query: [], success: 200 },
  'user-grants.grant': { method: 'POST', template: '/api/user-grants:grant', path: [], query: [], success: 200 },
  'user-grants.list': { method: 'GET', template: '/api/user-grants', path: [], query: ['userId'], success: 200 },
  'user-grants.revoke': { method: 'POST', template: '/api/user-grants:revoke', path: [], query: [], success: 200 },
  'user-settings.get': { method: 'GET', template: '/api/user-settings', path: [], query: ['scene', 'key'], success: 200 },
  'user-settings.update': { method: 'PUT', template: '/api/user-settings', path: [], query: [], success: 200 },
  'users.create': { method: 'POST', template: '/api/users', path: [], query: [], success: 201 },
  'users.delete': { method: 'DELETE', template: '/api/users', path: [], query: ['ids'], success: 200 },
  'users.detail': { method: 'GET', template: '/api/users/{id}:detail', path: ['id'], query: ['timeZone'], success: 200 },
  'users.disable': { method: 'POST', template: '/api/users:disable', path: [], query: [], success: 200 },
  'users.enable': { method: 'POST', template: '/api/users:enable', path: [], query: [], success: 200 },
  'users.get': { method: 'GET', template: '/api/users/{id}', path: ['id'], query: [], success: 200 },
  'users.import': { method: 'POST', template: '/api/users:import', path: [], query: [], success: 200 },
  'users.list': { method: 'POST', template: '/api/users:list', path: [], query: [], success: 200 },
  'users.lock': { method: 'POST', template: '/api/users:lock', path: [], query: [], success: 200 },
  'users.login-policy': { method: 'GET', template: '/api/users/{id}:login-policy', path: ['id'], query: [], success: 200 },
  'users.reset-password': { method: 'POST', template: '/api/users/{id}:reset-password', path: ['id'], query: [], success: 200 },
  'users.reset-two-factor': { method: 'POST', template: '/api/users:reset-two-factor', path: [], query: [], success: 200 },
  'users.revoke-trusted-devices': { method: 'POST', template: '/api/users:revoke-trusted-devices', path: [], query: [], success: 200 },
  'users.set-login-policy': { method: 'POST', template: '/api/users/{id}:set-login-policy', path: ['id'], query: [], success: 200 },
  'users.unlock': { method: 'POST', template: '/api/users:unlock', path: [], query: [], success: 200 },
  'users.update': { method: 'PUT', template: '/api/users/{id}', path: ['id'], query: [], success: 200 },
  'versions.get': { method: 'GET', template: '/api/versions/{id}', path: ['id'], query: [], success: 200 },
  'versions.list': { method: 'POST', template: '/api/versions:list', path: [], query: [], success: 200 },
  'versions.plan': { method: 'GET', template: '/api/versions/{id}:plan', path: ['id'], query: [], success: 200 },
  'versions.release-lock': { method: 'POST', template: '/api/versions/{id}:release-lock', path: ['id'], query: [], success: 200 },
  'versions.upgrade': { method: 'POST', template: '/api/versions/{id}:upgrade', path: ['id'], query: [], success: 200 },
  'webhook-deliveries.get': { method: 'GET', template: '/api/webhook-deliveries/{id}', path: ['id'], query: [], success: 200 },
  'webhook-deliveries.list': { method: 'POST', template: '/api/webhook-deliveries:list', path: [], query: [], success: 200 },
  'webhook-deliveries.redeliver': { method: 'POST', template: '/api/webhook-deliveries:redeliver', path: [], query: [], success: 200 },
  'webhook-subscriptions.create': { method: 'POST', template: '/api/webhook-subscriptions', path: [], query: [], success: 201 },
  'webhook-subscriptions.delete': { method: 'DELETE', template: '/api/webhook-subscriptions', path: [], query: ['ids'], success: 200 },
  'webhook-subscriptions.event-types': { method: 'GET', template: '/api/webhook-subscriptions:event-types', path: [], query: [], success: 200 },
  'webhook-subscriptions.get': { method: 'GET', template: '/api/webhook-subscriptions/{id}', path: ['id'], query: [], success: 200 },
  'webhook-subscriptions.list': { method: 'POST', template: '/api/webhook-subscriptions:list', path: [], query: [], success: 200 },
  'webhook-subscriptions.reset-secret': { method: 'POST', template: '/api/webhook-subscriptions/{id}:reset-secret', path: ['id'], query: [], success: 200 },
  'webhook-subscriptions.set-status': { method: 'POST', template: '/api/webhook-subscriptions/{id}:set-status', path: ['id'], query: [], success: 200 },
  'webhook-subscriptions.update': { method: 'PUT', template: '/api/webhook-subscriptions/{id}', path: ['id'], query: [], success: 200 },
  'workbench.widget-data': { method: 'GET', template: '/api/workbench:widget-data', path: [], query: ['key', 'days', 'offset'], success: 200 },
  'workbench.widgets': { method: 'GET', template: '/api/workbench:widgets', path: [], query: [], success: 200 },
  'workflow-assignees.departments': { method: 'GET', template: '/api/workflow-assignees:departments', path: [], query: [], success: 200 },
  'workflow-assignees.positions': { method: 'GET', template: '/api/workflow-assignees:positions', path: [], query: [], success: 200 },
  'workflow-assignees.roles': { method: 'GET', template: '/api/workflow-assignees:roles', path: [], query: [], success: 200 },
  'workflow-assignees.users': { method: 'GET', template: '/api/workflow-assignees:users', path: [], query: ['keyword', 'ids', 'limit'], success: 200 },
  'workflow-definitions.activity-types': { method: 'GET', template: '/api/workflow-definitions:activity-types', path: [], query: [], success: 200 },
  'workflow-definitions.archive': { method: 'POST', template: '/api/workflow-definitions:archive', path: [], query: [], success: 200 },
  'workflow-definitions.business-types': { method: 'GET', template: '/api/workflow-definitions:business-types', path: [], query: [], success: 200 },
  'workflow-definitions.copy': { method: 'POST', template: '/api/workflow-definitions/{id}:copy', path: ['id'], query: [], success: 200 },
  'workflow-definitions.create': { method: 'POST', template: '/api/workflow-definitions', path: [], query: [], success: 201 },
  'workflow-definitions.delete': { method: 'DELETE', template: '/api/workflow-definitions', path: [], query: ['ids'], success: 200 },
  'workflow-definitions.disable': { method: 'POST', template: '/api/workflow-definitions:disable', path: [], query: [], success: 200 },
  'workflow-definitions.export': { method: 'GET', template: '/api/workflow-definitions:export', path: [], query: ['ids'], success: 200 },
  'workflow-definitions.get': { method: 'GET', template: '/api/workflow-definitions/{id}', path: ['id'], query: [], success: 200 },
  'workflow-definitions.import': { method: 'POST', template: '/api/workflow-definitions:import', path: [], query: [], success: 200 },
  'workflow-definitions.list': { method: 'POST', template: '/api/workflow-definitions:list', path: [], query: [], success: 200 },
  'workflow-definitions.list-form-templates': { method: 'GET', template: '/api/workflow-definitions:list-form-templates', path: [], query: [], success: 200 },
  'workflow-definitions.new-version': { method: 'POST', template: '/api/workflow-definitions:new-version', path: [], query: [], success: 200 },
  'workflow-definitions.publish': { method: 'POST', template: '/api/workflow-definitions/{id}:publish', path: ['id'], query: [], success: 200 },
  'workflow-definitions.simulate': { method: 'POST', template: '/api/workflow-definitions/{id}:simulate', path: ['id'], query: [], success: 200 },
  'workflow-definitions.update': { method: 'PUT', template: '/api/workflow-definitions/{id}', path: ['id'], query: [], success: 200 },
  'workflow-instances.cancel': { method: 'POST', template: '/api/workflow-instances:cancel', path: [], query: [], success: 200 },
  'workflow-instances.get': { method: 'GET', template: '/api/workflow-instances/{id}', path: ['id'], query: [], success: 200 },
  'workflow-instances.jump': { method: 'POST', template: '/api/workflow-instances/{id}:jump', path: ['id'], query: [], success: 200 },
  'workflow-instances.list': { method: 'POST', template: '/api/workflow-instances:list', path: [], query: [], success: 200 },
  'workflow-instances.reassign': { method: 'POST', template: '/api/workflow-instances/{id}:reassign', path: ['id'], query: [], success: 200 },
  'workflow-instances.resume': { method: 'POST', template: '/api/workflow-instances:resume', path: [], query: [], success: 200 },
  'workflow-instances.retry': { method: 'POST', template: '/api/workflow-instances:retry', path: [], query: [], success: 200 },
  'workflow-instances.signal': { method: 'POST', template: '/api/workflow-instances:signal', path: [], query: [], success: 200 },
  'workflow-instances.start': { method: 'POST', template: '/api/workflow-instances:start', path: [], query: [], success: 200 },
  'workflow-instances.statistics': { method: 'GET', template: '/api/workflow-instances:statistics', path: [], query: ['from', 'to', 'definitionName'], success: 200 },
  'workflow-instances.suspend': { method: 'POST', template: '/api/workflow-instances:suspend', path: [], query: [], success: 200 },
  'workflow-instances.terminate': { method: 'POST', template: '/api/workflow-instances:terminate', path: [], query: [], success: 200 },
  'workflow-launches.get-form': { method: 'GET', template: '/api/workflow-launches:get-form', path: [], query: ['name'], success: 200 },
  'workflow-launches.list': { method: 'GET', template: '/api/workflow-launches', path: [], query: [], success: 200 },
  'workflow-launches.start': { method: 'POST', template: '/api/workflow-launches:start', path: [], query: [], success: 200 },
} as const satisfies Record<string, RouteDef>

export type OperationId = keyof typeof routes

type JsonBody<T> = T extends { content: { 'application/json': infer B } } ? B : never
type Params<T> = T extends { parameters: infer P } ? (P extends { path: infer A } ? (A extends object ? A : object) : object) & (P extends { query?: infer Q } ? (Q extends object ? Q : object) : object) : object
/** 操作的请求类型：有请求体取请求体，否则是路由值与查询串的并集 */
type BodyOf<T> = T extends { requestBody?: infer R } ? JsonBody<NonNullable<R>> : never
export type RequestOf<Id extends OperationId> = [BodyOf<operations[Id]>] extends [never] ? Params<operations[Id]> : BodyOf<operations[Id]>
type SuccessCode<Id extends OperationId> = (typeof routes)[Id]['success']
/** 操作的成功响应类型 */
export type ResponseOf<Id extends OperationId> = operations[Id]['responses'] extends infer R ? (SuccessCode<Id> extends keyof R ? JsonBody<R[SuccessCode<Id>]> : never) : never

/** 资源 `access-logs` 的操作 */
export const accessLogs = {
  get: (request: RequestOf<'access-logs.get'>, options?: CallOptions) => invoke<RequestOf<'access-logs.get'>, ResponseOf<'access-logs.get'>>('access-logs.get', routes['access-logs.get'], request, options),
  list: (request: RequestOf<'access-logs.list'>, options?: CallOptions) => invoke<RequestOf<'access-logs.list'>, ResponseOf<'access-logs.list'>>('access-logs.list', routes['access-logs.list'], request, options),
}

/** 资源 `ai-assistants` 的操作 */
export const aiAssistants = {
  create: (request: RequestOf<'ai-assistants.create'>, options?: CallOptions) => invoke<RequestOf<'ai-assistants.create'>, ResponseOf<'ai-assistants.create'>>('ai-assistants.create', routes['ai-assistants.create'], request, options),
  delete: (request: RequestOf<'ai-assistants.delete'>, options?: CallOptions) => invoke<RequestOf<'ai-assistants.delete'>, ResponseOf<'ai-assistants.delete'>>('ai-assistants.delete', routes['ai-assistants.delete'], request, options),
  get: (request: RequestOf<'ai-assistants.get'>, options?: CallOptions) => invoke<RequestOf<'ai-assistants.get'>, ResponseOf<'ai-assistants.get'>>('ai-assistants.get', routes['ai-assistants.get'], request, options),
  list: (request: RequestOf<'ai-assistants.list'>, options?: CallOptions) => invoke<RequestOf<'ai-assistants.list'>, ResponseOf<'ai-assistants.list'>>('ai-assistants.list', routes['ai-assistants.list'], request, options),
  setDefault: (request: RequestOf<'ai-assistants.set-default'>, options?: CallOptions) => invoke<RequestOf<'ai-assistants.set-default'>, ResponseOf<'ai-assistants.set-default'>>('ai-assistants.set-default', routes['ai-assistants.set-default'], request, options),
  setStatus: (request: RequestOf<'ai-assistants.set-status'>, options?: CallOptions) => invoke<RequestOf<'ai-assistants.set-status'>, ResponseOf<'ai-assistants.set-status'>>('ai-assistants.set-status', routes['ai-assistants.set-status'], request, options),
  tools: (request: RequestOf<'ai-assistants.tools'>, options?: CallOptions) => invoke<RequestOf<'ai-assistants.tools'>, ResponseOf<'ai-assistants.tools'>>('ai-assistants.tools', routes['ai-assistants.tools'], request, options),
  update: (request: RequestOf<'ai-assistants.update'>, options?: CallOptions) => invoke<RequestOf<'ai-assistants.update'>, ResponseOf<'ai-assistants.update'>>('ai-assistants.update', routes['ai-assistants.update'], request, options),
}

/** 资源 `ai-prompts` 的操作 */
export const aiPrompts = {
  create: (request: RequestOf<'ai-prompts.create'>, options?: CallOptions) => invoke<RequestOf<'ai-prompts.create'>, ResponseOf<'ai-prompts.create'>>('ai-prompts.create', routes['ai-prompts.create'], request, options),
  delete: (request: RequestOf<'ai-prompts.delete'>, options?: CallOptions) => invoke<RequestOf<'ai-prompts.delete'>, ResponseOf<'ai-prompts.delete'>>('ai-prompts.delete', routes['ai-prompts.delete'], request, options),
  get: (request: RequestOf<'ai-prompts.get'>, options?: CallOptions) => invoke<RequestOf<'ai-prompts.get'>, ResponseOf<'ai-prompts.get'>>('ai-prompts.get', routes['ai-prompts.get'], request, options),
  list: (request: RequestOf<'ai-prompts.list'>, options?: CallOptions) => invoke<RequestOf<'ai-prompts.list'>, ResponseOf<'ai-prompts.list'>>('ai-prompts.list', routes['ai-prompts.list'], request, options),
  setStatus: (request: RequestOf<'ai-prompts.set-status'>, options?: CallOptions) => invoke<RequestOf<'ai-prompts.set-status'>, ResponseOf<'ai-prompts.set-status'>>('ai-prompts.set-status', routes['ai-prompts.set-status'], request, options),
  update: (request: RequestOf<'ai-prompts.update'>, options?: CallOptions) => invoke<RequestOf<'ai-prompts.update'>, ResponseOf<'ai-prompts.update'>>('ai-prompts.update', routes['ai-prompts.update'], request, options),
}

/** 资源 `ai-providers` 的操作 */
export const aiProviders = {
  create: (request: RequestOf<'ai-providers.create'>, options?: CallOptions) => invoke<RequestOf<'ai-providers.create'>, ResponseOf<'ai-providers.create'>>('ai-providers.create', routes['ai-providers.create'], request, options),
  delete: (request: RequestOf<'ai-providers.delete'>, options?: CallOptions) => invoke<RequestOf<'ai-providers.delete'>, ResponseOf<'ai-providers.delete'>>('ai-providers.delete', routes['ai-providers.delete'], request, options),
  get: (request: RequestOf<'ai-providers.get'>, options?: CallOptions) => invoke<RequestOf<'ai-providers.get'>, ResponseOf<'ai-providers.get'>>('ai-providers.get', routes['ai-providers.get'], request, options),
  list: (request: RequestOf<'ai-providers.list'>, options?: CallOptions) => invoke<RequestOf<'ai-providers.list'>, ResponseOf<'ai-providers.list'>>('ai-providers.list', routes['ai-providers.list'], request, options),
  setDefault: (request: RequestOf<'ai-providers.set-default'>, options?: CallOptions) => invoke<RequestOf<'ai-providers.set-default'>, ResponseOf<'ai-providers.set-default'>>('ai-providers.set-default', routes['ai-providers.set-default'], request, options),
  setStatus: (request: RequestOf<'ai-providers.set-status'>, options?: CallOptions) => invoke<RequestOf<'ai-providers.set-status'>, ResponseOf<'ai-providers.set-status'>>('ai-providers.set-status', routes['ai-providers.set-status'], request, options),
  test: (request: RequestOf<'ai-providers.test'>, options?: CallOptions) => invoke<RequestOf<'ai-providers.test'>, ResponseOf<'ai-providers.test'>>('ai-providers.test', routes['ai-providers.test'], request, options),
  update: (request: RequestOf<'ai-providers.update'>, options?: CallOptions) => invoke<RequestOf<'ai-providers.update'>, ResponseOf<'ai-providers.update'>>('ai-providers.update', routes['ai-providers.update'], request, options),
}

/** 资源 `api-credentials` 的操作 */
export const apiCredentials = {
  list: (request: RequestOf<'api-credentials.list'>, options?: CallOptions) => invoke<RequestOf<'api-credentials.list'>, ResponseOf<'api-credentials.list'>>('api-credentials.list', routes['api-credentials.list'], request, options),
  setRateLimit: (request: RequestOf<'api-credentials.set-rate-limit'>, options?: CallOptions) => invoke<RequestOf<'api-credentials.set-rate-limit'>, ResponseOf<'api-credentials.set-rate-limit'>>('api-credentials.set-rate-limit', routes['api-credentials.set-rate-limit'], request, options),
  setStatus: (request: RequestOf<'api-credentials.set-status'>, options?: CallOptions) => invoke<RequestOf<'api-credentials.set-status'>, ResponseOf<'api-credentials.set-status'>>('api-credentials.set-status', routes['api-credentials.set-status'], request, options),
}

/** 资源 `approvals` 的操作 */
export const approvals = {
  get: (request: RequestOf<'approvals.get'>, options?: CallOptions) => invoke<RequestOf<'approvals.get'>, ResponseOf<'approvals.get'>>('approvals.get', routes['approvals.get'], request, options),
  getForm: (request: RequestOf<'approvals.get-form'>, options?: CallOptions) => invoke<RequestOf<'approvals.get-form'>, ResponseOf<'approvals.get-form'>>('approvals.get-form', routes['approvals.get-form'], request, options),
  listCc: (request: RequestOf<'approvals.list-cc'>, options?: CallOptions) => invoke<RequestOf<'approvals.list-cc'>, ResponseOf<'approvals.list-cc'>>('approvals.list-cc', routes['approvals.list-cc'], request, options),
  listDone: (request: RequestOf<'approvals.list-done'>, options?: CallOptions) => invoke<RequestOf<'approvals.list-done'>, ResponseOf<'approvals.list-done'>>('approvals.list-done', routes['approvals.list-done'], request, options),
  listStarted: (request: RequestOf<'approvals.list-started'>, options?: CallOptions) => invoke<RequestOf<'approvals.list-started'>, ResponseOf<'approvals.list-started'>>('approvals.list-started', routes['approvals.list-started'], request, options),
  presignAttachment: (request: RequestOf<'approvals.presign-attachment'>, options?: CallOptions) => invoke<RequestOf<'approvals.presign-attachment'>, ResponseOf<'approvals.presign-attachment'>>('approvals.presign-attachment', routes['approvals.presign-attachment'], request, options),
  revoke: (request: RequestOf<'approvals.revoke'>, options?: CallOptions) => invoke<RequestOf<'approvals.revoke'>, ResponseOf<'approvals.revoke'>>('approvals.revoke', routes['approvals.revoke'], request, options),
  urge: (request: RequestOf<'approvals.urge'>, options?: CallOptions) => invoke<RequestOf<'approvals.urge'>, ResponseOf<'approvals.urge'>>('approvals.urge', routes['approvals.urge'], request, options),
  withdraw: (request: RequestOf<'approvals.withdraw'>, options?: CallOptions) => invoke<RequestOf<'approvals.withdraw'>, ResponseOf<'approvals.withdraw'>>('approvals.withdraw', routes['approvals.withdraw'], request, options),
}

/** 资源 `auth` 的操作 */
export const auth = {
  activateRoles: (request: RequestOf<'auth.activate-roles'>, options?: CallOptions) => invoke<RequestOf<'auth.activate-roles'>, ResponseOf<'auth.activate-roles'>>('auth.activate-roles', routes['auth.activate-roles'], request, options),
  beginPasskeyLogin: (request: RequestOf<'auth.begin-passkey-login'>, options?: CallOptions) => invoke<RequestOf<'auth.begin-passkey-login'>, ResponseOf<'auth.begin-passkey-login'>>('auth.begin-passkey-login', routes['auth.begin-passkey-login'], request, options),
  captcha: (request: RequestOf<'auth.captcha'>, options?: CallOptions) => invoke<RequestOf<'auth.captcha'>, ResponseOf<'auth.captcha'>>('auth.captcha', routes['auth.captcha'], request, options),
  externalLogin: (request: RequestOf<'auth.external-login'>, options?: CallOptions) => invoke<RequestOf<'auth.external-login'>, ResponseOf<'auth.external-login'>>('auth.external-login', routes['auth.external-login'], request, options),
  lock: (request: RequestOf<'auth.lock'>, options?: CallOptions) => invoke<RequestOf<'auth.lock'>, ResponseOf<'auth.lock'>>('auth.lock', routes['auth.lock'], request, options),
  login: (request: RequestOf<'auth.login'>, options?: CallOptions) => invoke<RequestOf<'auth.login'>, ResponseOf<'auth.login'>>('auth.login', routes['auth.login'], request, options),
  loginByCode: (request: RequestOf<'auth.login-by-code'>, options?: CallOptions) => invoke<RequestOf<'auth.login-by-code'>, ResponseOf<'auth.login-by-code'>>('auth.login-by-code', routes['auth.login-by-code'], request, options),
  loginByPasskey: (request: RequestOf<'auth.login-by-passkey'>, options?: CallOptions) => invoke<RequestOf<'auth.login-by-passkey'>, ResponseOf<'auth.login-by-passkey'>>('auth.login-by-passkey', routes['auth.login-by-passkey'], request, options),
  loginConfig: (request: RequestOf<'auth.login-config'>, options?: CallOptions) => invoke<RequestOf<'auth.login-config'>, ResponseOf<'auth.login-config'>>('auth.login-config', routes['auth.login-config'], request, options),
  logout: (request: RequestOf<'auth.logout'>, options?: CallOptions) => invoke<RequestOf<'auth.logout'>, ResponseOf<'auth.logout'>>('auth.logout', routes['auth.logout'], request, options),
  me: (request: RequestOf<'auth.me'>, options?: CallOptions) => invoke<RequestOf<'auth.me'>, ResponseOf<'auth.me'>>('auth.me', routes['auth.me'], request, options),
  permissions: (request: RequestOf<'auth.permissions'>, options?: CallOptions) => invoke<RequestOf<'auth.permissions'>, ResponseOf<'auth.permissions'>>('auth.permissions', routes['auth.permissions'], request, options),
  refresh: (request: RequestOf<'auth.refresh'>, options?: CallOptions) => invoke<RequestOf<'auth.refresh'>, ResponseOf<'auth.refresh'>>('auth.refresh', routes['auth.refresh'], request, options),
  register: (request: RequestOf<'auth.register'>, options?: CallOptions) => invoke<RequestOf<'auth.register'>, ResponseOf<'auth.register'>>('auth.register', routes['auth.register'], request, options),
  requestPasswordReset: (request: RequestOf<'auth.request-password-reset'>, options?: CallOptions) => invoke<RequestOf<'auth.request-password-reset'>, ResponseOf<'auth.request-password-reset'>>('auth.request-password-reset', routes['auth.request-password-reset'], request, options),
  resetPassword: (request: RequestOf<'auth.reset-password'>, options?: CallOptions) => invoke<RequestOf<'auth.reset-password'>, ResponseOf<'auth.reset-password'>>('auth.reset-password', routes['auth.reset-password'], request, options),
  sendLoginCode: (request: RequestOf<'auth.send-login-code'>, options?: CallOptions) => invoke<RequestOf<'auth.send-login-code'>, ResponseOf<'auth.send-login-code'>>('auth.send-login-code', routes['auth.send-login-code'], request, options),
  sendStepUpCode: (request: RequestOf<'auth.send-step-up-code'>, options?: CallOptions) => invoke<RequestOf<'auth.send-step-up-code'>, ResponseOf<'auth.send-step-up-code'>>('auth.send-step-up-code', routes['auth.send-step-up-code'], request, options),
  sendTwoFactorCode: (request: RequestOf<'auth.send-two-factor-code'>, options?: CallOptions) => invoke<RequestOf<'auth.send-two-factor-code'>, ResponseOf<'auth.send-two-factor-code'>>('auth.send-two-factor-code', routes['auth.send-two-factor-code'], request, options),
  sessionRoles: (request: RequestOf<'auth.session-roles'>, options?: CallOptions) => invoke<RequestOf<'auth.session-roles'>, ResponseOf<'auth.session-roles'>>('auth.session-roles', routes['auth.session-roles'], request, options),
  stepUp: (request: RequestOf<'auth.step-up'>, options?: CallOptions) => invoke<RequestOf<'auth.step-up'>, ResponseOf<'auth.step-up'>>('auth.step-up', routes['auth.step-up'], request, options),
  stepUpMethods: (request: RequestOf<'auth.step-up-methods'>, options?: CallOptions) => invoke<RequestOf<'auth.step-up-methods'>, ResponseOf<'auth.step-up-methods'>>('auth.step-up-methods', routes['auth.step-up-methods'], request, options),
  switchTenant: (request: RequestOf<'auth.switch-tenant'>, options?: CallOptions) => invoke<RequestOf<'auth.switch-tenant'>, ResponseOf<'auth.switch-tenant'>>('auth.switch-tenant', routes['auth.switch-tenant'], request, options),
  unlock: (request: RequestOf<'auth.unlock'>, options?: CallOptions) => invoke<RequestOf<'auth.unlock'>, ResponseOf<'auth.unlock'>>('auth.unlock', routes['auth.unlock'], request, options),
  verifyTwoFactor: (request: RequestOf<'auth.verify-two-factor'>, options?: CallOptions) => invoke<RequestOf<'auth.verify-two-factor'>, ResponseOf<'auth.verify-two-factor'>>('auth.verify-two-factor', routes['auth.verify-two-factor'], request, options),
}

/** 资源 `bot-configs` 的操作 */
export const botConfigs = {
  create: (request: RequestOf<'bot-configs.create'>, options?: CallOptions) => invoke<RequestOf<'bot-configs.create'>, ResponseOf<'bot-configs.create'>>('bot-configs.create', routes['bot-configs.create'], request, options),
  delete: (request: RequestOf<'bot-configs.delete'>, options?: CallOptions) => invoke<RequestOf<'bot-configs.delete'>, ResponseOf<'bot-configs.delete'>>('bot-configs.delete', routes['bot-configs.delete'], request, options),
  get: (request: RequestOf<'bot-configs.get'>, options?: CallOptions) => invoke<RequestOf<'bot-configs.get'>, ResponseOf<'bot-configs.get'>>('bot-configs.get', routes['bot-configs.get'], request, options),
  list: (request: RequestOf<'bot-configs.list'>, options?: CallOptions) => invoke<RequestOf<'bot-configs.list'>, ResponseOf<'bot-configs.list'>>('bot-configs.list', routes['bot-configs.list'], request, options),
  setDefault: (request: RequestOf<'bot-configs.set-default'>, options?: CallOptions) => invoke<RequestOf<'bot-configs.set-default'>, ResponseOf<'bot-configs.set-default'>>('bot-configs.set-default', routes['bot-configs.set-default'], request, options),
  update: (request: RequestOf<'bot-configs.update'>, options?: CallOptions) => invoke<RequestOf<'bot-configs.update'>, ResponseOf<'bot-configs.update'>>('bot-configs.update', routes['bot-configs.update'], request, options),
}

/** 资源 `caches` 的操作 */
export const caches = {
  delete: (request: RequestOf<'caches.delete'>, options?: CallOptions) => invoke<RequestOf<'caches.delete'>, ResponseOf<'caches.delete'>>('caches.delete', routes['caches.delete'], request, options),
  deleteByPrefix: (request: RequestOf<'caches.delete-by-prefix'>, options?: CallOptions) => invoke<RequestOf<'caches.delete-by-prefix'>, ResponseOf<'caches.delete-by-prefix'>>('caches.delete-by-prefix', routes['caches.delete-by-prefix'], request, options),
  inspect: (request: RequestOf<'caches.inspect'>, options?: CallOptions) => invoke<RequestOf<'caches.inspect'>, ResponseOf<'caches.inspect'>>('caches.inspect', routes['caches.inspect'], request, options),
  keys: (request: RequestOf<'caches.keys'>, options?: CallOptions) => invoke<RequestOf<'caches.keys'>, ResponseOf<'caches.keys'>>('caches.keys', routes['caches.keys'], request, options),
  namespaces: (request: RequestOf<'caches.namespaces'>, options?: CallOptions) => invoke<RequestOf<'caches.namespaces'>, ResponseOf<'caches.namespaces'>>('caches.namespaces', routes['caches.namespaces'], request, options),
  update: (request: RequestOf<'caches.update'>, options?: CallOptions) => invoke<RequestOf<'caches.update'>, ResponseOf<'caches.update'>>('caches.update', routes['caches.update'], request, options),
}

/** 资源 `chat-audit` 的操作 */
export const chatAudit = {
  get: (request: RequestOf<'chat-audit.get'>, options?: CallOptions) => invoke<RequestOf<'chat-audit.get'>, ResponseOf<'chat-audit.get'>>('chat-audit.get', routes['chat-audit.get'], request, options),
  list: (request: RequestOf<'chat-audit.list'>, options?: CallOptions) => invoke<RequestOf<'chat-audit.list'>, ResponseOf<'chat-audit.list'>>('chat-audit.list', routes['chat-audit.list'], request, options),
  listCalls: (request: RequestOf<'chat-audit.list-calls'>, options?: CallOptions) => invoke<RequestOf<'chat-audit.list-calls'>, ResponseOf<'chat-audit.list-calls'>>('chat-audit.list-calls', routes['chat-audit.list-calls'], request, options),
  members: (request: RequestOf<'chat-audit.members'>, options?: CallOptions) => invoke<RequestOf<'chat-audit.members'>, ResponseOf<'chat-audit.members'>>('chat-audit.members', routes['chat-audit.members'], request, options),
}

/** 资源 `chat-calls` 的操作 */
export const chatCalls = {
  accept: (request: RequestOf<'chat-calls.accept'>, options?: CallOptions) => invoke<RequestOf<'chat-calls.accept'>, ResponseOf<'chat-calls.accept'>>('chat-calls.accept', routes['chat-calls.accept'], request, options),
  active: (request: RequestOf<'chat-calls.active'>, options?: CallOptions) => invoke<RequestOf<'chat-calls.active'>, ResponseOf<'chat-calls.active'>>('chat-calls.active', routes['chat-calls.active'], request, options),
  hangup: (request: RequestOf<'chat-calls.hangup'>, options?: CallOptions) => invoke<RequestOf<'chat-calls.hangup'>, ResponseOf<'chat-calls.hangup'>>('chat-calls.hangup', routes['chat-calls.hangup'], request, options),
  iceServers: (request: RequestOf<'chat-calls.ice-servers'>, options?: CallOptions) => invoke<RequestOf<'chat-calls.ice-servers'>, ResponseOf<'chat-calls.ice-servers'>>('chat-calls.ice-servers', routes['chat-calls.ice-servers'], request, options),
  join: (request: RequestOf<'chat-calls.join'>, options?: CallOptions) => invoke<RequestOf<'chat-calls.join'>, ResponseOf<'chat-calls.join'>>('chat-calls.join', routes['chat-calls.join'], request, options),
  ongoing: (request: RequestOf<'chat-calls.ongoing'>, options?: CallOptions) => invoke<RequestOf<'chat-calls.ongoing'>, ResponseOf<'chat-calls.ongoing'>>('chat-calls.ongoing', routes['chat-calls.ongoing'], request, options),
  reject: (request: RequestOf<'chat-calls.reject'>, options?: CallOptions) => invoke<RequestOf<'chat-calls.reject'>, ResponseOf<'chat-calls.reject'>>('chat-calls.reject', routes['chat-calls.reject'], request, options),
  settings: (request: RequestOf<'chat-calls.settings'>, options?: CallOptions) => invoke<RequestOf<'chat-calls.settings'>, ResponseOf<'chat-calls.settings'>>('chat-calls.settings', routes['chat-calls.settings'], request, options),
  start: (request: RequestOf<'chat-calls.start'>, options?: CallOptions) => invoke<RequestOf<'chat-calls.start'>, ResponseOf<'chat-calls.start'>>('chat-calls.start', routes['chat-calls.start'], request, options),
}

/** 资源 `chat-conversations` 的操作 */
export const chatConversations = {
  addMembers: (request: RequestOf<'chat-conversations.add-members'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.add-members'>, ResponseOf<'chat-conversations.add-members'>>('chat-conversations.add-members', routes['chat-conversations.add-members'], request, options),
  assistants: (request: RequestOf<'chat-conversations.assistants'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.assistants'>, ResponseOf<'chat-conversations.assistants'>>('chat-conversations.assistants', routes['chat-conversations.assistants'], request, options),
  createGroup: (request: RequestOf<'chat-conversations.create-group'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.create-group'>, ResponseOf<'chat-conversations.create-group'>>('chat-conversations.create-group', routes['chat-conversations.create-group'], request, options),
  departmentTree: (request: RequestOf<'chat-conversations.department-tree'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.department-tree'>, ResponseOf<'chat-conversations.department-tree'>>('chat-conversations.department-tree', routes['chat-conversations.department-tree'], request, options),
  dissolve: (request: RequestOf<'chat-conversations.dissolve'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.dissolve'>, ResponseOf<'chat-conversations.dissolve'>>('chat-conversations.dissolve', routes['chat-conversations.dissolve'], request, options),
  hide: (request: RequestOf<'chat-conversations.hide'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.hide'>, ResponseOf<'chat-conversations.hide'>>('chat-conversations.hide', routes['chat-conversations.hide'], request, options),
  leave: (request: RequestOf<'chat-conversations.leave'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.leave'>, ResponseOf<'chat-conversations.leave'>>('chat-conversations.leave', routes['chat-conversations.leave'], request, options),
  markRead: (request: RequestOf<'chat-conversations.mark-read'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.mark-read'>, ResponseOf<'chat-conversations.mark-read'>>('chat-conversations.mark-read', routes['chat-conversations.mark-read'], request, options),
  members: (request: RequestOf<'chat-conversations.members'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.members'>, ResponseOf<'chat-conversations.members'>>('chat-conversations.members', routes['chat-conversations.members'], request, options),
  mine: (request: RequestOf<'chat-conversations.mine'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.mine'>, ResponseOf<'chat-conversations.mine'>>('chat-conversations.mine', routes['chat-conversations.mine'], request, options),
  mute: (request: RequestOf<'chat-conversations.mute'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.mute'>, ResponseOf<'chat-conversations.mute'>>('chat-conversations.mute', routes['chat-conversations.mute'], request, options),
  openAssistant: (request: RequestOf<'chat-conversations.open-assistant'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.open-assistant'>, ResponseOf<'chat-conversations.open-assistant'>>('chat-conversations.open-assistant', routes['chat-conversations.open-assistant'], request, options),
  openDepartment: (request: RequestOf<'chat-conversations.open-department'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.open-department'>, ResponseOf<'chat-conversations.open-department'>>('chat-conversations.open-department', routes['chat-conversations.open-department'], request, options),
  openSingle: (request: RequestOf<'chat-conversations.open-single'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.open-single'>, ResponseOf<'chat-conversations.open-single'>>('chat-conversations.open-single', routes['chat-conversations.open-single'], request, options),
  pin: (request: RequestOf<'chat-conversations.pin'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.pin'>, ResponseOf<'chat-conversations.pin'>>('chat-conversations.pin', routes['chat-conversations.pin'], request, options),
  readPositions: (request: RequestOf<'chat-conversations.read-positions'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.read-positions'>, ResponseOf<'chat-conversations.read-positions'>>('chat-conversations.read-positions', routes['chat-conversations.read-positions'], request, options),
  removeMembers: (request: RequestOf<'chat-conversations.remove-members'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.remove-members'>, ResponseOf<'chat-conversations.remove-members'>>('chat-conversations.remove-members', routes['chat-conversations.remove-members'], request, options),
  setMemberRole: (request: RequestOf<'chat-conversations.set-member-role'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.set-member-role'>, ResponseOf<'chat-conversations.set-member-role'>>('chat-conversations.set-member-role', routes['chat-conversations.set-member-role'], request, options),
  silenceMembers: (request: RequestOf<'chat-conversations.silence-members'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.silence-members'>, ResponseOf<'chat-conversations.silence-members'>>('chat-conversations.silence-members', routes['chat-conversations.silence-members'], request, options),
  transferOwner: (request: RequestOf<'chat-conversations.transfer-owner'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.transfer-owner'>, ResponseOf<'chat-conversations.transfer-owner'>>('chat-conversations.transfer-owner', routes['chat-conversations.transfer-owner'], request, options),
  updateInfo: (request: RequestOf<'chat-conversations.update-info'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.update-info'>, ResponseOf<'chat-conversations.update-info'>>('chat-conversations.update-info', routes['chat-conversations.update-info'], request, options),
  userOptions: (request: RequestOf<'chat-conversations.user-options'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.user-options'>, ResponseOf<'chat-conversations.user-options'>>('chat-conversations.user-options', routes['chat-conversations.user-options'], request, options),
  userProfile: (request: RequestOf<'chat-conversations.user-profile'>, options?: CallOptions) => invoke<RequestOf<'chat-conversations.user-profile'>, ResponseOf<'chat-conversations.user-profile'>>('chat-conversations.user-profile', routes['chat-conversations.user-profile'], request, options),
}

/** 资源 `chat-messages` 的操作 */
export const chatMessages = {
  edit: (request: RequestOf<'chat-messages.edit'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.edit'>, ResponseOf<'chat-messages.edit'>>('chat-messages.edit', routes['chat-messages.edit'], request, options),
  fastUpload: (request: RequestOf<'chat-messages.fast-upload'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.fast-upload'>, ResponseOf<'chat-messages.fast-upload'>>('chat-messages.fast-upload', routes['chat-messages.fast-upload'], request, options),
  forward: (request: RequestOf<'chat-messages.forward'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.forward'>, ResponseOf<'chat-messages.forward'>>('chat-messages.forward', routes['chat-messages.forward'], request, options),
  history: (request: RequestOf<'chat-messages.history'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.history'>, ResponseOf<'chat-messages.history'>>('chat-messages.history', routes['chat-messages.history'], request, options),
  media: (request: RequestOf<'chat-messages.media'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.media'>, ResponseOf<'chat-messages.media'>>('chat-messages.media', routes['chat-messages.media'], request, options),
  pin: (request: RequestOf<'chat-messages.pin'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.pin'>, ResponseOf<'chat-messages.pin'>>('chat-messages.pin', routes['chat-messages.pin'], request, options),
  pinned: (request: RequestOf<'chat-messages.pinned'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.pinned'>, ResponseOf<'chat-messages.pinned'>>('chat-messages.pinned', routes['chat-messages.pinned'], request, options),
  presign: (request: RequestOf<'chat-messages.presign'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.presign'>, ResponseOf<'chat-messages.presign'>>('chat-messages.presign', routes['chat-messages.presign'], request, options),
  react: (request: RequestOf<'chat-messages.react'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.react'>, ResponseOf<'chat-messages.react'>>('chat-messages.react', routes['chat-messages.react'], request, options),
  recall: (request: RequestOf<'chat-messages.recall'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.recall'>, ResponseOf<'chat-messages.recall'>>('chat-messages.recall', routes['chat-messages.recall'], request, options),
  replyAssistant: (request: RequestOf<'chat-messages.reply-assistant'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.reply-assistant'>, ResponseOf<'chat-messages.reply-assistant'>>('chat-messages.reply-assistant', routes['chat-messages.reply-assistant'], request, options),
  search: (request: RequestOf<'chat-messages.search'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.search'>, ResponseOf<'chat-messages.search'>>('chat-messages.search', routes['chat-messages.search'], request, options),
  searchAll: (request: RequestOf<'chat-messages.search-all'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.search-all'>, ResponseOf<'chat-messages.search-all'>>('chat-messages.search-all', routes['chat-messages.search-all'], request, options),
  send: (request: RequestOf<'chat-messages.send'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.send'>, ResponseOf<'chat-messages.send'>>('chat-messages.send', routes['chat-messages.send'], request, options),
  unpin: (request: RequestOf<'chat-messages.unpin'>, options?: CallOptions) => invoke<RequestOf<'chat-messages.unpin'>, ResponseOf<'chat-messages.unpin'>>('chat-messages.unpin', routes['chat-messages.unpin'], request, options),
}

/** 资源 `codegen-datasources` 的操作 */
export const codegenDatasources = {
  create: (request: RequestOf<'codegen-datasources.create'>, options?: CallOptions) => invoke<RequestOf<'codegen-datasources.create'>, ResponseOf<'codegen-datasources.create'>>('codegen-datasources.create', routes['codegen-datasources.create'], request, options),
  delete: (request: RequestOf<'codegen-datasources.delete'>, options?: CallOptions) => invoke<RequestOf<'codegen-datasources.delete'>, ResponseOf<'codegen-datasources.delete'>>('codegen-datasources.delete', routes['codegen-datasources.delete'], request, options),
  get: (request: RequestOf<'codegen-datasources.get'>, options?: CallOptions) => invoke<RequestOf<'codegen-datasources.get'>, ResponseOf<'codegen-datasources.get'>>('codegen-datasources.get', routes['codegen-datasources.get'], request, options),
  list: (request: RequestOf<'codegen-datasources.list'>, options?: CallOptions) => invoke<RequestOf<'codegen-datasources.list'>, ResponseOf<'codegen-datasources.list'>>('codegen-datasources.list', routes['codegen-datasources.list'], request, options),
  options: (request: RequestOf<'codegen-datasources.options'>, options?: CallOptions) => invoke<RequestOf<'codegen-datasources.options'>, ResponseOf<'codegen-datasources.options'>>('codegen-datasources.options', routes['codegen-datasources.options'], request, options),
  setStatus: (request: RequestOf<'codegen-datasources.set-status'>, options?: CallOptions) => invoke<RequestOf<'codegen-datasources.set-status'>, ResponseOf<'codegen-datasources.set-status'>>('codegen-datasources.set-status', routes['codegen-datasources.set-status'], request, options),
  testConnection: (request: RequestOf<'codegen-datasources.test-connection'>, options?: CallOptions) => invoke<RequestOf<'codegen-datasources.test-connection'>, ResponseOf<'codegen-datasources.test-connection'>>('codegen-datasources.test-connection', routes['codegen-datasources.test-connection'], request, options),
  update: (request: RequestOf<'codegen-datasources.update'>, options?: CallOptions) => invoke<RequestOf<'codegen-datasources.update'>, ResponseOf<'codegen-datasources.update'>>('codegen-datasources.update', routes['codegen-datasources.update'], request, options),
}

/** 资源 `codegen-histories` 的操作 */
export const codegenHistories = {
  get: (request: RequestOf<'codegen-histories.get'>, options?: CallOptions) => invoke<RequestOf<'codegen-histories.get'>, ResponseOf<'codegen-histories.get'>>('codegen-histories.get', routes['codegen-histories.get'], request, options),
  list: (request: RequestOf<'codegen-histories.list'>, options?: CallOptions) => invoke<RequestOf<'codegen-histories.list'>, ResponseOf<'codegen-histories.list'>>('codegen-histories.list', routes['codegen-histories.list'], request, options),
}

/** 资源 `codegen-runtime` 的操作 */
export const codegenRuntime = {
  getSchema: (request: RequestOf<'codegen-runtime.get-schema'>, options?: CallOptions) => invoke<RequestOf<'codegen-runtime.get-schema'>, ResponseOf<'codegen-runtime.get-schema'>>('codegen-runtime.get-schema', routes['codegen-runtime.get-schema'], request, options),
  list: (request: RequestOf<'codegen-runtime.list'>, options?: CallOptions) => invoke<RequestOf<'codegen-runtime.list'>, ResponseOf<'codegen-runtime.list'>>('codegen-runtime.list', routes['codegen-runtime.list'], request, options),
}

/** 资源 `codegen-table-columns` 的操作 */
export const codegenTableColumns = {
  list: (request: RequestOf<'codegen-table-columns.list'>, options?: CallOptions) => invoke<RequestOf<'codegen-table-columns.list'>, ResponseOf<'codegen-table-columns.list'>>('codegen-table-columns.list', routes['codegen-table-columns.list'], request, options),
  save: (request: RequestOf<'codegen-table-columns.save'>, options?: CallOptions) => invoke<RequestOf<'codegen-table-columns.save'>, ResponseOf<'codegen-table-columns.save'>>('codegen-table-columns.save', routes['codegen-table-columns.save'], request, options),
}

/** 资源 `codegen-tables` 的操作 */
export const codegenTables = {
  dbTables: (request: RequestOf<'codegen-tables.db-tables'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.db-tables'>, ResponseOf<'codegen-tables.db-tables'>>('codegen-tables.db-tables', routes['codegen-tables.db-tables'], request, options),
  delete: (request: RequestOf<'codegen-tables.delete'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.delete'>, ResponseOf<'codegen-tables.delete'>>('codegen-tables.delete', routes['codegen-tables.delete'], request, options),
  generate: (request: RequestOf<'codegen-tables.generate'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.generate'>, ResponseOf<'codegen-tables.generate'>>('codegen-tables.generate', routes['codegen-tables.generate'], request, options),
  get: (request: RequestOf<'codegen-tables.get'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.get'>, ResponseOf<'codegen-tables.get'>>('codegen-tables.get', routes['codegen-tables.get'], request, options),
  import: (request: RequestOf<'codegen-tables.import'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.import'>, ResponseOf<'codegen-tables.import'>>('codegen-tables.import', routes['codegen-tables.import'], request, options),
  list: (request: RequestOf<'codegen-tables.list'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.list'>, ResponseOf<'codegen-tables.list'>>('codegen-tables.list', routes['codegen-tables.list'], request, options),
  options: (request: RequestOf<'codegen-tables.options'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.options'>, ResponseOf<'codegen-tables.options'>>('codegen-tables.options', routes['codegen-tables.options'], request, options),
  preview: (request: RequestOf<'codegen-tables.preview'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.preview'>, ResponseOf<'codegen-tables.preview'>>('codegen-tables.preview', routes['codegen-tables.preview'], request, options),
  setStatus: (request: RequestOf<'codegen-tables.set-status'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.set-status'>, ResponseOf<'codegen-tables.set-status'>>('codegen-tables.set-status', routes['codegen-tables.set-status'], request, options),
  syncSchema: (request: RequestOf<'codegen-tables.sync-schema'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.sync-schema'>, ResponseOf<'codegen-tables.sync-schema'>>('codegen-tables.sync-schema', routes['codegen-tables.sync-schema'], request, options),
  update: (request: RequestOf<'codegen-tables.update'>, options?: CallOptions) => invoke<RequestOf<'codegen-tables.update'>, ResponseOf<'codegen-tables.update'>>('codegen-tables.update', routes['codegen-tables.update'], request, options),
}

/** 资源 `codegen-templates` 的操作 */
export const codegenTemplates = {
  create: (request: RequestOf<'codegen-templates.create'>, options?: CallOptions) => invoke<RequestOf<'codegen-templates.create'>, ResponseOf<'codegen-templates.create'>>('codegen-templates.create', routes['codegen-templates.create'], request, options),
  delete: (request: RequestOf<'codegen-templates.delete'>, options?: CallOptions) => invoke<RequestOf<'codegen-templates.delete'>, ResponseOf<'codegen-templates.delete'>>('codegen-templates.delete', routes['codegen-templates.delete'], request, options),
  get: (request: RequestOf<'codegen-templates.get'>, options?: CallOptions) => invoke<RequestOf<'codegen-templates.get'>, ResponseOf<'codegen-templates.get'>>('codegen-templates.get', routes['codegen-templates.get'], request, options),
  list: (request: RequestOf<'codegen-templates.list'>, options?: CallOptions) => invoke<RequestOf<'codegen-templates.list'>, ResponseOf<'codegen-templates.list'>>('codegen-templates.list', routes['codegen-templates.list'], request, options),
  setStatus: (request: RequestOf<'codegen-templates.set-status'>, options?: CallOptions) => invoke<RequestOf<'codegen-templates.set-status'>, ResponseOf<'codegen-templates.set-status'>>('codegen-templates.set-status', routes['codegen-templates.set-status'], request, options),
  update: (request: RequestOf<'codegen-templates.update'>, options?: CallOptions) => invoke<RequestOf<'codegen-templates.update'>, ResponseOf<'codegen-templates.update'>>('codegen-templates.update', routes['codegen-templates.update'], request, options),
  validate: (request: RequestOf<'codegen-templates.validate'>, options?: CallOptions) => invoke<RequestOf<'codegen-templates.validate'>, ResponseOf<'codegen-templates.validate'>>('codegen-templates.validate', routes['codegen-templates.validate'], request, options),
}

/** 资源 `condition-hits` 的操作 */
export const conditionHits = {
  get: (request: RequestOf<'condition-hits.get'>, options?: CallOptions) => invoke<RequestOf<'condition-hits.get'>, ResponseOf<'condition-hits.get'>>('condition-hits.get', routes['condition-hits.get'], request, options),
  list: (request: RequestOf<'condition-hits.list'>, options?: CallOptions) => invoke<RequestOf<'condition-hits.list'>, ResponseOf<'condition-hits.list'>>('condition-hits.list', routes['condition-hits.list'], request, options),
}

/** 资源 `configs` 的操作 */
export const configs = {
  create: (request: RequestOf<'configs.create'>, options?: CallOptions) => invoke<RequestOf<'configs.create'>, ResponseOf<'configs.create'>>('configs.create', routes['configs.create'], request, options),
  delete: (request: RequestOf<'configs.delete'>, options?: CallOptions) => invoke<RequestOf<'configs.delete'>, ResponseOf<'configs.delete'>>('configs.delete', routes['configs.delete'], request, options),
  get: (request: RequestOf<'configs.get'>, options?: CallOptions) => invoke<RequestOf<'configs.get'>, ResponseOf<'configs.get'>>('configs.get', routes['configs.get'], request, options),
  list: (request: RequestOf<'configs.list'>, options?: CallOptions) => invoke<RequestOf<'configs.list'>, ResponseOf<'configs.list'>>('configs.list', routes['configs.list'], request, options),
  update: (request: RequestOf<'configs.update'>, options?: CallOptions) => invoke<RequestOf<'configs.update'>, ResponseOf<'configs.update'>>('configs.update', routes['configs.update'], request, options),
}

/** 资源 `constraint-rules` 的操作 */
export const constraintRules = {
  create: (request: RequestOf<'constraint-rules.create'>, options?: CallOptions) => invoke<RequestOf<'constraint-rules.create'>, ResponseOf<'constraint-rules.create'>>('constraint-rules.create', routes['constraint-rules.create'], request, options),
  delete: (request: RequestOf<'constraint-rules.delete'>, options?: CallOptions) => invoke<RequestOf<'constraint-rules.delete'>, ResponseOf<'constraint-rules.delete'>>('constraint-rules.delete', routes['constraint-rules.delete'], request, options),
  get: (request: RequestOf<'constraint-rules.get'>, options?: CallOptions) => invoke<RequestOf<'constraint-rules.get'>, ResponseOf<'constraint-rules.get'>>('constraint-rules.get', routes['constraint-rules.get'], request, options),
  list: (request: RequestOf<'constraint-rules.list'>, options?: CallOptions) => invoke<RequestOf<'constraint-rules.list'>, ResponseOf<'constraint-rules.list'>>('constraint-rules.list', routes['constraint-rules.list'], request, options),
  setStatus: (request: RequestOf<'constraint-rules.set-status'>, options?: CallOptions) => invoke<RequestOf<'constraint-rules.set-status'>, ResponseOf<'constraint-rules.set-status'>>('constraint-rules.set-status', routes['constraint-rules.set-status'], request, options),
  update: (request: RequestOf<'constraint-rules.update'>, options?: CallOptions) => invoke<RequestOf<'constraint-rules.update'>, ResponseOf<'constraint-rules.update'>>('constraint-rules.update', routes['constraint-rules.update'], request, options),
}

/** 资源 `data-scope-dimensions` 的操作 */
export const dataScopeDimensions = {
  list: (request: RequestOf<'data-scope-dimensions.list'>, options?: CallOptions) => invoke<RequestOf<'data-scope-dimensions.list'>, ResponseOf<'data-scope-dimensions.list'>>('data-scope-dimensions.list', routes['data-scope-dimensions.list'], request, options),
  options: (request: RequestOf<'data-scope-dimensions.options'>, options?: CallOptions) => invoke<RequestOf<'data-scope-dimensions.options'>, ResponseOf<'data-scope-dimensions.options'>>('data-scope-dimensions.options', routes['data-scope-dimensions.options'], request, options),
}

/** 资源 `delegations` 的操作 */
export const delegations = {
  create: (request: RequestOf<'delegations.create'>, options?: CallOptions) => invoke<RequestOf<'delegations.create'>, ResponseOf<'delegations.create'>>('delegations.create', routes['delegations.create'], request, options),
  delete: (request: RequestOf<'delegations.delete'>, options?: CallOptions) => invoke<RequestOf<'delegations.delete'>, ResponseOf<'delegations.delete'>>('delegations.delete', routes['delegations.delete'], request, options),
  list: (request: RequestOf<'delegations.list'>, options?: CallOptions) => invoke<RequestOf<'delegations.list'>, ResponseOf<'delegations.list'>>('delegations.list', routes['delegations.list'], request, options),
  revoke: (request: RequestOf<'delegations.revoke'>, options?: CallOptions) => invoke<RequestOf<'delegations.revoke'>, ResponseOf<'delegations.revoke'>>('delegations.revoke', routes['delegations.revoke'], request, options),
}

/** 资源 `departments` 的操作 */
export const departments = {
  create: (request: RequestOf<'departments.create'>, options?: CallOptions) => invoke<RequestOf<'departments.create'>, ResponseOf<'departments.create'>>('departments.create', routes['departments.create'], request, options),
  delete: (request: RequestOf<'departments.delete'>, options?: CallOptions) => invoke<RequestOf<'departments.delete'>, ResponseOf<'departments.delete'>>('departments.delete', routes['departments.delete'], request, options),
  get: (request: RequestOf<'departments.get'>, options?: CallOptions) => invoke<RequestOf<'departments.get'>, ResponseOf<'departments.get'>>('departments.get', routes['departments.get'], request, options),
  move: (request: RequestOf<'departments.move'>, options?: CallOptions) => invoke<RequestOf<'departments.move'>, ResponseOf<'departments.move'>>('departments.move', routes['departments.move'], request, options),
  tree: (request: RequestOf<'departments.tree'>, options?: CallOptions) => invoke<RequestOf<'departments.tree'>, ResponseOf<'departments.tree'>>('departments.tree', routes['departments.tree'], request, options),
  update: (request: RequestOf<'departments.update'>, options?: CallOptions) => invoke<RequestOf<'departments.update'>, ResponseOf<'departments.update'>>('departments.update', routes['departments.update'], request, options),
}

/** 资源 `dict-items` 的操作 */
export const dictItems = {
  create: (request: RequestOf<'dict-items.create'>, options?: CallOptions) => invoke<RequestOf<'dict-items.create'>, ResponseOf<'dict-items.create'>>('dict-items.create', routes['dict-items.create'], request, options),
  delete: (request: RequestOf<'dict-items.delete'>, options?: CallOptions) => invoke<RequestOf<'dict-items.delete'>, ResponseOf<'dict-items.delete'>>('dict-items.delete', routes['dict-items.delete'], request, options),
  get: (request: RequestOf<'dict-items.get'>, options?: CallOptions) => invoke<RequestOf<'dict-items.get'>, ResponseOf<'dict-items.get'>>('dict-items.get', routes['dict-items.get'], request, options),
  list: (request: RequestOf<'dict-items.list'>, options?: CallOptions) => invoke<RequestOf<'dict-items.list'>, ResponseOf<'dict-items.list'>>('dict-items.list', routes['dict-items.list'], request, options),
  tree: (request: RequestOf<'dict-items.tree'>, options?: CallOptions) => invoke<RequestOf<'dict-items.tree'>, ResponseOf<'dict-items.tree'>>('dict-items.tree', routes['dict-items.tree'], request, options),
  update: (request: RequestOf<'dict-items.update'>, options?: CallOptions) => invoke<RequestOf<'dict-items.update'>, ResponseOf<'dict-items.update'>>('dict-items.update', routes['dict-items.update'], request, options),
}

/** 资源 `dicts` 的操作 */
export const dicts = {
  create: (request: RequestOf<'dicts.create'>, options?: CallOptions) => invoke<RequestOf<'dicts.create'>, ResponseOf<'dicts.create'>>('dicts.create', routes['dicts.create'], request, options),
  delete: (request: RequestOf<'dicts.delete'>, options?: CallOptions) => invoke<RequestOf<'dicts.delete'>, ResponseOf<'dicts.delete'>>('dicts.delete', routes['dicts.delete'], request, options),
  get: (request: RequestOf<'dicts.get'>, options?: CallOptions) => invoke<RequestOf<'dicts.get'>, ResponseOf<'dicts.get'>>('dicts.get', routes['dicts.get'], request, options),
  list: (request: RequestOf<'dicts.list'>, options?: CallOptions) => invoke<RequestOf<'dicts.list'>, ResponseOf<'dicts.list'>>('dicts.list', routes['dicts.list'], request, options),
  options: (request: RequestOf<'dicts.options'>, options?: CallOptions) => invoke<RequestOf<'dicts.options'>, ResponseOf<'dicts.options'>>('dicts.options', routes['dicts.options'], request, options),
  update: (request: RequestOf<'dicts.update'>, options?: CallOptions) => invoke<RequestOf<'dicts.update'>, ResponseOf<'dicts.update'>>('dicts.update', routes['dicts.update'], request, options),
}

/** 资源 `diff-logs` 的操作 */
export const diffLogs = {
  get: (request: RequestOf<'diff-logs.get'>, options?: CallOptions) => invoke<RequestOf<'diff-logs.get'>, ResponseOf<'diff-logs.get'>>('diff-logs.get', routes['diff-logs.get'], request, options),
  list: (request: RequestOf<'diff-logs.list'>, options?: CallOptions) => invoke<RequestOf<'diff-logs.list'>, ResponseOf<'diff-logs.list'>>('diff-logs.list', routes['diff-logs.list'], request, options),
}

/** 资源 `editions` 的操作 */
export const editions = {
  create: (request: RequestOf<'editions.create'>, options?: CallOptions) => invoke<RequestOf<'editions.create'>, ResponseOf<'editions.create'>>('editions.create', routes['editions.create'], request, options),
  delete: (request: RequestOf<'editions.delete'>, options?: CallOptions) => invoke<RequestOf<'editions.delete'>, ResponseOf<'editions.delete'>>('editions.delete', routes['editions.delete'], request, options),
  get: (request: RequestOf<'editions.get'>, options?: CallOptions) => invoke<RequestOf<'editions.get'>, ResponseOf<'editions.get'>>('editions.get', routes['editions.get'], request, options),
  list: (request: RequestOf<'editions.list'>, options?: CallOptions) => invoke<RequestOf<'editions.list'>, ResponseOf<'editions.list'>>('editions.list', routes['editions.list'], request, options),
  setPermissions: (request: RequestOf<'editions.set-permissions'>, options?: CallOptions) => invoke<RequestOf<'editions.set-permissions'>, ResponseOf<'editions.set-permissions'>>('editions.set-permissions', routes['editions.set-permissions'], request, options),
  update: (request: RequestOf<'editions.update'>, options?: CallOptions) => invoke<RequestOf<'editions.update'>, ResponseOf<'editions.update'>>('editions.update', routes['editions.update'], request, options),
}

/** 资源 `email-configs` 的操作 */
export const emailConfigs = {
  create: (request: RequestOf<'email-configs.create'>, options?: CallOptions) => invoke<RequestOf<'email-configs.create'>, ResponseOf<'email-configs.create'>>('email-configs.create', routes['email-configs.create'], request, options),
  delete: (request: RequestOf<'email-configs.delete'>, options?: CallOptions) => invoke<RequestOf<'email-configs.delete'>, ResponseOf<'email-configs.delete'>>('email-configs.delete', routes['email-configs.delete'], request, options),
  get: (request: RequestOf<'email-configs.get'>, options?: CallOptions) => invoke<RequestOf<'email-configs.get'>, ResponseOf<'email-configs.get'>>('email-configs.get', routes['email-configs.get'], request, options),
  list: (request: RequestOf<'email-configs.list'>, options?: CallOptions) => invoke<RequestOf<'email-configs.list'>, ResponseOf<'email-configs.list'>>('email-configs.list', routes['email-configs.list'], request, options),
  setDefault: (request: RequestOf<'email-configs.set-default'>, options?: CallOptions) => invoke<RequestOf<'email-configs.set-default'>, ResponseOf<'email-configs.set-default'>>('email-configs.set-default', routes['email-configs.set-default'], request, options),
  update: (request: RequestOf<'email-configs.update'>, options?: CallOptions) => invoke<RequestOf<'email-configs.update'>, ResponseOf<'email-configs.update'>>('email-configs.update', routes['email-configs.update'], request, options),
}

/** 资源 `emails` 的操作 */
export const emails = {
  cancel: (request: RequestOf<'emails.cancel'>, options?: CallOptions) => invoke<RequestOf<'emails.cancel'>, ResponseOf<'emails.cancel'>>('emails.cancel', routes['emails.cancel'], request, options),
  delete: (request: RequestOf<'emails.delete'>, options?: CallOptions) => invoke<RequestOf<'emails.delete'>, ResponseOf<'emails.delete'>>('emails.delete', routes['emails.delete'], request, options),
  get: (request: RequestOf<'emails.get'>, options?: CallOptions) => invoke<RequestOf<'emails.get'>, ResponseOf<'emails.get'>>('emails.get', routes['emails.get'], request, options),
  list: (request: RequestOf<'emails.list'>, options?: CallOptions) => invoke<RequestOf<'emails.list'>, ResponseOf<'emails.list'>>('emails.list', routes['emails.list'], request, options),
  resend: (request: RequestOf<'emails.resend'>, options?: CallOptions) => invoke<RequestOf<'emails.resend'>, ResponseOf<'emails.resend'>>('emails.resend', routes['emails.resend'], request, options),
}

/** 资源 `exception-logs` 的操作 */
export const exceptionLogs = {
  get: (request: RequestOf<'exception-logs.get'>, options?: CallOptions) => invoke<RequestOf<'exception-logs.get'>, ResponseOf<'exception-logs.get'>>('exception-logs.get', routes['exception-logs.get'], request, options),
  list: (request: RequestOf<'exception-logs.list'>, options?: CallOptions) => invoke<RequestOf<'exception-logs.list'>, ResponseOf<'exception-logs.list'>>('exception-logs.list', routes['exception-logs.list'], request, options),
}

/** 资源 `export-tasks` 的操作 */
export const exportTasks = {
  cancel: (request: RequestOf<'export-tasks.cancel'>, options?: CallOptions) => invoke<RequestOf<'export-tasks.cancel'>, ResponseOf<'export-tasks.cancel'>>('export-tasks.cancel', routes['export-tasks.cancel'], request, options),
  delete: (request: RequestOf<'export-tasks.delete'>, options?: CallOptions) => invoke<RequestOf<'export-tasks.delete'>, ResponseOf<'export-tasks.delete'>>('export-tasks.delete', routes['export-tasks.delete'], request, options),
  get: (request: RequestOf<'export-tasks.get'>, options?: CallOptions) => invoke<RequestOf<'export-tasks.get'>, ResponseOf<'export-tasks.get'>>('export-tasks.get', routes['export-tasks.get'], request, options),
  list: (request: RequestOf<'export-tasks.list'>, options?: CallOptions) => invoke<RequestOf<'export-tasks.list'>, ResponseOf<'export-tasks.list'>>('export-tasks.list', routes['export-tasks.list'], request, options),
  submit: (request: RequestOf<'export-tasks.submit'>, options?: CallOptions) => invoke<RequestOf<'export-tasks.submit'>, ResponseOf<'export-tasks.submit'>>('export-tasks.submit', routes['export-tasks.submit'], request, options),
}

/** 资源 `external-parties` 的操作 */
export const externalParties = {
  attachAccounts: (request: RequestOf<'external-parties.attach-accounts'>, options?: CallOptions) => invoke<RequestOf<'external-parties.attach-accounts'>, ResponseOf<'external-parties.attach-accounts'>>('external-parties.attach-accounts', routes['external-parties.attach-accounts'], request, options),
  categories: (request: RequestOf<'external-parties.categories'>, options?: CallOptions) => invoke<RequestOf<'external-parties.categories'>, ResponseOf<'external-parties.categories'>>('external-parties.categories', routes['external-parties.categories'], request, options),
  create: (request: RequestOf<'external-parties.create'>, options?: CallOptions) => invoke<RequestOf<'external-parties.create'>, ResponseOf<'external-parties.create'>>('external-parties.create', routes['external-parties.create'], request, options),
  delete: (request: RequestOf<'external-parties.delete'>, options?: CallOptions) => invoke<RequestOf<'external-parties.delete'>, ResponseOf<'external-parties.delete'>>('external-parties.delete', routes['external-parties.delete'], request, options),
  detachAccounts: (request: RequestOf<'external-parties.detach-accounts'>, options?: CallOptions) => invoke<RequestOf<'external-parties.detach-accounts'>, ResponseOf<'external-parties.detach-accounts'>>('external-parties.detach-accounts', routes['external-parties.detach-accounts'], request, options),
  get: (request: RequestOf<'external-parties.get'>, options?: CallOptions) => invoke<RequestOf<'external-parties.get'>, ResponseOf<'external-parties.get'>>('external-parties.get', routes['external-parties.get'], request, options),
  list: (request: RequestOf<'external-parties.list'>, options?: CallOptions) => invoke<RequestOf<'external-parties.list'>, ResponseOf<'external-parties.list'>>('external-parties.list', routes['external-parties.list'], request, options),
  setMaster: (request: RequestOf<'external-parties.set-master'>, options?: CallOptions) => invoke<RequestOf<'external-parties.set-master'>, ResponseOf<'external-parties.set-master'>>('external-parties.set-master', routes['external-parties.set-master'], request, options),
  setStatus: (request: RequestOf<'external-parties.set-status'>, options?: CallOptions) => invoke<RequestOf<'external-parties.set-status'>, ResponseOf<'external-parties.set-status'>>('external-parties.set-status', routes['external-parties.set-status'], request, options),
  update: (request: RequestOf<'external-parties.update'>, options?: CallOptions) => invoke<RequestOf<'external-parties.update'>, ResponseOf<'external-parties.update'>>('external-parties.update', routes['external-parties.update'], request, options),
}

/** 资源 `field-security` 的操作 */
export const fieldSecurity = {
  create: (request: RequestOf<'field-security.create'>, options?: CallOptions) => invoke<RequestOf<'field-security.create'>, ResponseOf<'field-security.create'>>('field-security.create', routes['field-security.create'], request, options),
  delete: (request: RequestOf<'field-security.delete'>, options?: CallOptions) => invoke<RequestOf<'field-security.delete'>, ResponseOf<'field-security.delete'>>('field-security.delete', routes['field-security.delete'], request, options),
  entities: (request: RequestOf<'field-security.entities'>, options?: CallOptions) => invoke<RequestOf<'field-security.entities'>, ResponseOf<'field-security.entities'>>('field-security.entities', routes['field-security.entities'], request, options),
  get: (request: RequestOf<'field-security.get'>, options?: CallOptions) => invoke<RequestOf<'field-security.get'>, ResponseOf<'field-security.get'>>('field-security.get', routes['field-security.get'], request, options),
  list: (request: RequestOf<'field-security.list'>, options?: CallOptions) => invoke<RequestOf<'field-security.list'>, ResponseOf<'field-security.list'>>('field-security.list', routes['field-security.list'], request, options),
  update: (request: RequestOf<'field-security.update'>, options?: CallOptions) => invoke<RequestOf<'field-security.update'>, ResponseOf<'field-security.update'>>('field-security.update', routes['field-security.update'], request, options),
}

/** 资源 `files` 的操作 */
export const files = {
  abortUpload: (request: RequestOf<'files.abort-upload'>, options?: CallOptions) => invoke<RequestOf<'files.abort-upload'>, ResponseOf<'files.abort-upload'>>('files.abort-upload', routes['files.abort-upload'], request, options),
  completeUpload: (request: RequestOf<'files.complete-upload'>, options?: CallOptions) => invoke<RequestOf<'files.complete-upload'>, ResponseOf<'files.complete-upload'>>('files.complete-upload', routes['files.complete-upload'], request, options),
  copyStorage: (request: RequestOf<'files.copy-storage'>, options?: CallOptions) => invoke<RequestOf<'files.copy-storage'>, ResponseOf<'files.copy-storage'>>('files.copy-storage', routes['files.copy-storage'], request, options),
  delete: (request: RequestOf<'files.delete'>, options?: CallOptions) => invoke<RequestOf<'files.delete'>, ResponseOf<'files.delete'>>('files.delete', routes['files.delete'], request, options),
  fastUpload: (request: RequestOf<'files.fast-upload'>, options?: CallOptions) => invoke<RequestOf<'files.fast-upload'>, ResponseOf<'files.fast-upload'>>('files.fast-upload', routes['files.fast-upload'], request, options),
  get: (request: RequestOf<'files.get'>, options?: CallOptions) => invoke<RequestOf<'files.get'>, ResponseOf<'files.get'>>('files.get', routes['files.get'], request, options),
  list: (request: RequestOf<'files.list'>, options?: CallOptions) => invoke<RequestOf<'files.list'>, ResponseOf<'files.list'>>('files.list', routes['files.list'], request, options),
  presign: (request: RequestOf<'files.presign'>, options?: CallOptions) => invoke<RequestOf<'files.presign'>, ResponseOf<'files.presign'>>('files.presign', routes['files.presign'], request, options),
  setPrimaryStorage: (request: RequestOf<'files.set-primary-storage'>, options?: CallOptions) => invoke<RequestOf<'files.set-primary-storage'>, ResponseOf<'files.set-primary-storage'>>('files.set-primary-storage', routes['files.set-primary-storage'], request, options),
  setStatus: (request: RequestOf<'files.set-status'>, options?: CallOptions) => invoke<RequestOf<'files.set-status'>, ResponseOf<'files.set-status'>>('files.set-status', routes['files.set-status'], request, options),
  setStorageStatus: (request: RequestOf<'files.set-storage-status'>, options?: CallOptions) => invoke<RequestOf<'files.set-storage-status'>, ResponseOf<'files.set-storage-status'>>('files.set-storage-status', routes['files.set-storage-status'], request, options),
  signUploadParts: (request: RequestOf<'files.sign-upload-parts'>, options?: CallOptions) => invoke<RequestOf<'files.sign-upload-parts'>, ResponseOf<'files.sign-upload-parts'>>('files.sign-upload-parts', routes['files.sign-upload-parts'], request, options),
  startUpload: (request: RequestOf<'files.start-upload'>, options?: CallOptions) => invoke<RequestOf<'files.start-upload'>, ResponseOf<'files.start-upload'>>('files.start-upload', routes['files.start-upload'], request, options),
  storages: (request: RequestOf<'files.storages'>, options?: CallOptions) => invoke<RequestOf<'files.storages'>, ResponseOf<'files.storages'>>('files.storages', routes['files.storages'], request, options),
  update: (request: RequestOf<'files.update'>, options?: CallOptions) => invoke<RequestOf<'files.update'>, ResponseOf<'files.update'>>('files.update', routes['files.update'], request, options),
  uploadPolicy: (request: RequestOf<'files.upload-policy'>, options?: CallOptions) => invoke<RequestOf<'files.upload-policy'>, ResponseOf<'files.upload-policy'>>('files.upload-policy', routes['files.upload-policy'], request, options),
  uploadSession: (request: RequestOf<'files.upload-session'>, options?: CallOptions) => invoke<RequestOf<'files.upload-session'>, ResponseOf<'files.upload-session'>>('files.upload-session', routes['files.upload-session'], request, options),
  verifyStorage: (request: RequestOf<'files.verify-storage'>, options?: CallOptions) => invoke<RequestOf<'files.verify-storage'>, ResponseOf<'files.verify-storage'>>('files.verify-storage', routes['files.verify-storage'], request, options),
}

/** 资源 `form-options` 的操作 */
export const formOptions = {
  list: (request: RequestOf<'form-options.list'>, options?: CallOptions) => invoke<RequestOf<'form-options.list'>, ResponseOf<'form-options.list'>>('form-options.list', routes['form-options.list'], request, options),
}

/** 资源 `form-templates` 的操作 */
export const formTemplates = {
  create: (request: RequestOf<'form-templates.create'>, options?: CallOptions) => invoke<RequestOf<'form-templates.create'>, ResponseOf<'form-templates.create'>>('form-templates.create', routes['form-templates.create'], request, options),
  delete: (request: RequestOf<'form-templates.delete'>, options?: CallOptions) => invoke<RequestOf<'form-templates.delete'>, ResponseOf<'form-templates.delete'>>('form-templates.delete', routes['form-templates.delete'], request, options),
  get: (request: RequestOf<'form-templates.get'>, options?: CallOptions) => invoke<RequestOf<'form-templates.get'>, ResponseOf<'form-templates.get'>>('form-templates.get', routes['form-templates.get'], request, options),
  getVersion: (request: RequestOf<'form-templates.get-version'>, options?: CallOptions) => invoke<RequestOf<'form-templates.get-version'>, ResponseOf<'form-templates.get-version'>>('form-templates.get-version', routes['form-templates.get-version'], request, options),
  list: (request: RequestOf<'form-templates.list'>, options?: CallOptions) => invoke<RequestOf<'form-templates.list'>, ResponseOf<'form-templates.list'>>('form-templates.list', routes['form-templates.list'], request, options),
  listOptionSources: (request: RequestOf<'form-templates.list-option-sources'>, options?: CallOptions) => invoke<RequestOf<'form-templates.list-option-sources'>, ResponseOf<'form-templates.list-option-sources'>>('form-templates.list-option-sources', routes['form-templates.list-option-sources'], request, options),
  listVersions: (request: RequestOf<'form-templates.list-versions'>, options?: CallOptions) => invoke<RequestOf<'form-templates.list-versions'>, ResponseOf<'form-templates.list-versions'>>('form-templates.list-versions', routes['form-templates.list-versions'], request, options),
  publish: (request: RequestOf<'form-templates.publish'>, options?: CallOptions) => invoke<RequestOf<'form-templates.publish'>, ResponseOf<'form-templates.publish'>>('form-templates.publish', routes['form-templates.publish'], request, options),
  setStatus: (request: RequestOf<'form-templates.set-status'>, options?: CallOptions) => invoke<RequestOf<'form-templates.set-status'>, ResponseOf<'form-templates.set-status'>>('form-templates.set-status', routes['form-templates.set-status'], request, options),
  update: (request: RequestOf<'form-templates.update'>, options?: CallOptions) => invoke<RequestOf<'form-templates.update'>, ResponseOf<'form-templates.update'>>('form-templates.update', routes['form-templates.update'], request, options),
}

/** 资源 `impersonation` 的操作 */
export const impersonation = {
  candidates: (request: RequestOf<'impersonation.candidates'>, options?: CallOptions) => invoke<RequestOf<'impersonation.candidates'>, ResponseOf<'impersonation.candidates'>>('impersonation.candidates', routes['impersonation.candidates'], request, options),
  start: (request: RequestOf<'impersonation.start'>, options?: CallOptions) => invoke<RequestOf<'impersonation.start'>, ResponseOf<'impersonation.start'>>('impersonation.start', routes['impersonation.start'], request, options),
  stop: (request: RequestOf<'impersonation.stop'>, options?: CallOptions) => invoke<RequestOf<'impersonation.stop'>, ResponseOf<'impersonation.stop'>>('impersonation.stop', routes['impersonation.stop'], request, options),
}

/** 资源 `import-histories` 的操作 */
export const importHistories = {
  create: (request: RequestOf<'import-histories.create'>, options?: CallOptions) => invoke<RequestOf<'import-histories.create'>, ResponseOf<'import-histories.create'>>('import-histories.create', routes['import-histories.create'], request, options),
  recent: (request: RequestOf<'import-histories.recent'>, options?: CallOptions) => invoke<RequestOf<'import-histories.recent'>, ResponseOf<'import-histories.recent'>>('import-histories.recent', routes['import-histories.recent'], request, options),
}

/** 资源 `import-tasks` 的操作 */
export const importTasks = {
  get: (request: RequestOf<'import-tasks.get'>, options?: CallOptions) => invoke<RequestOf<'import-tasks.get'>, ResponseOf<'import-tasks.get'>>('import-tasks.get', routes['import-tasks.get'], request, options),
  submit: (request: RequestOf<'import-tasks.submit'>, options?: CallOptions) => invoke<RequestOf<'import-tasks.submit'>, ResponseOf<'import-tasks.submit'>>('import-tasks.submit', routes['import-tasks.submit'], request, options),
}

/** 资源 `inbound-webhooks` 的操作 */
export const inboundWebhooks = {
  get: (request: RequestOf<'inbound-webhooks.get'>, options?: CallOptions) => invoke<RequestOf<'inbound-webhooks.get'>, ResponseOf<'inbound-webhooks.get'>>('inbound-webhooks.get', routes['inbound-webhooks.get'], request, options),
  list: (request: RequestOf<'inbound-webhooks.list'>, options?: CallOptions) => invoke<RequestOf<'inbound-webhooks.list'>, ResponseOf<'inbound-webhooks.list'>>('inbound-webhooks.list', routes['inbound-webhooks.list'], request, options),
  replay: (request: RequestOf<'inbound-webhooks.replay'>, options?: CallOptions) => invoke<RequestOf<'inbound-webhooks.replay'>, ResponseOf<'inbound-webhooks.replay'>>('inbound-webhooks.replay', routes['inbound-webhooks.replay'], request, options),
}

/** 资源 `inbox` 的操作 */
export const inbox = {
  banners: (request: RequestOf<'inbox.banners'>, options?: CallOptions) => invoke<RequestOf<'inbox.banners'>, ResponseOf<'inbox.banners'>>('inbox.banners', routes['inbox.banners'], request, options),
  confirm: (request: RequestOf<'inbox.confirm'>, options?: CallOptions) => invoke<RequestOf<'inbox.confirm'>, ResponseOf<'inbox.confirm'>>('inbox.confirm', routes['inbox.confirm'], request, options),
  delete: (request: RequestOf<'inbox.delete'>, options?: CallOptions) => invoke<RequestOf<'inbox.delete'>, ResponseOf<'inbox.delete'>>('inbox.delete', routes['inbox.delete'], request, options),
  list: (request: RequestOf<'inbox.list'>, options?: CallOptions) => invoke<RequestOf<'inbox.list'>, ResponseOf<'inbox.list'>>('inbox.list', routes['inbox.list'], request, options),
  mandatory: (request: RequestOf<'inbox.mandatory'>, options?: CallOptions) => invoke<RequestOf<'inbox.mandatory'>, ResponseOf<'inbox.mandatory'>>('inbox.mandatory', routes['inbox.mandatory'], request, options),
  markAllRead: (request: RequestOf<'inbox.mark-all-read'>, options?: CallOptions) => invoke<RequestOf<'inbox.mark-all-read'>, ResponseOf<'inbox.mark-all-read'>>('inbox.mark-all-read', routes['inbox.mark-all-read'], request, options),
  markPopupShown: (request: RequestOf<'inbox.mark-popup-shown'>, options?: CallOptions) => invoke<RequestOf<'inbox.mark-popup-shown'>, ResponseOf<'inbox.mark-popup-shown'>>('inbox.mark-popup-shown', routes['inbox.mark-popup-shown'], request, options),
  markRead: (request: RequestOf<'inbox.mark-read'>, options?: CallOptions) => invoke<RequestOf<'inbox.mark-read'>, ResponseOf<'inbox.mark-read'>>('inbox.mark-read', routes['inbox.mark-read'], request, options),
  popups: (request: RequestOf<'inbox.popups'>, options?: CallOptions) => invoke<RequestOf<'inbox.popups'>, ResponseOf<'inbox.popups'>>('inbox.popups', routes['inbox.popups'], request, options),
}

/** 资源 `job-runs` 的操作 */
export const jobRuns = {
  list: (request: RequestOf<'job-runs.list'>, options?: CallOptions) => invoke<RequestOf<'job-runs.list'>, ResponseOf<'job-runs.list'>>('job-runs.list', routes['job-runs.list'], request, options),
}

/** 资源 `jobs` 的操作 */
export const jobs = {
  create: (request: RequestOf<'jobs.create'>, options?: CallOptions) => invoke<RequestOf<'jobs.create'>, ResponseOf<'jobs.create'>>('jobs.create', routes['jobs.create'], request, options),
  delete: (request: RequestOf<'jobs.delete'>, options?: CallOptions) => invoke<RequestOf<'jobs.delete'>, ResponseOf<'jobs.delete'>>('jobs.delete', routes['jobs.delete'], request, options),
  get: (request: RequestOf<'jobs.get'>, options?: CallOptions) => invoke<RequestOf<'jobs.get'>, ResponseOf<'jobs.get'>>('jobs.get', routes['jobs.get'], request, options),
  list: (request: RequestOf<'jobs.list'>, options?: CallOptions) => invoke<RequestOf<'jobs.list'>, ResponseOf<'jobs.list'>>('jobs.list', routes['jobs.list'], request, options),
  pause: (request: RequestOf<'jobs.pause'>, options?: CallOptions) => invoke<RequestOf<'jobs.pause'>, ResponseOf<'jobs.pause'>>('jobs.pause', routes['jobs.pause'], request, options),
  reschedule: (request: RequestOf<'jobs.reschedule'>, options?: CallOptions) => invoke<RequestOf<'jobs.reschedule'>, ResponseOf<'jobs.reschedule'>>('jobs.reschedule', routes['jobs.reschedule'], request, options),
  restore: (request: RequestOf<'jobs.restore'>, options?: CallOptions) => invoke<RequestOf<'jobs.restore'>, ResponseOf<'jobs.restore'>>('jobs.restore', routes['jobs.restore'], request, options),
  resume: (request: RequestOf<'jobs.resume'>, options?: CallOptions) => invoke<RequestOf<'jobs.resume'>, ResponseOf<'jobs.resume'>>('jobs.resume', routes['jobs.resume'], request, options),
  trigger: (request: RequestOf<'jobs.trigger'>, options?: CallOptions) => invoke<RequestOf<'jobs.trigger'>, ResponseOf<'jobs.trigger'>>('jobs.trigger', routes['jobs.trigger'], request, options),
  types: (request: RequestOf<'jobs.types'>, options?: CallOptions) => invoke<RequestOf<'jobs.types'>, ResponseOf<'jobs.types'>>('jobs.types', routes['jobs.types'], request, options),
  validateSchedule: (request: RequestOf<'jobs.validate-schedule'>, options?: CallOptions) => invoke<RequestOf<'jobs.validate-schedule'>, ResponseOf<'jobs.validate-schedule'>>('jobs.validate-schedule', routes['jobs.validate-schedule'], request, options),
}

/** 资源 `knowledge-documents` 的操作 */
export const knowledgeDocuments = {
  delete: (request: RequestOf<'knowledge-documents.delete'>, options?: CallOptions) => invoke<RequestOf<'knowledge-documents.delete'>, ResponseOf<'knowledge-documents.delete'>>('knowledge-documents.delete', routes['knowledge-documents.delete'], request, options),
  get: (request: RequestOf<'knowledge-documents.get'>, options?: CallOptions) => invoke<RequestOf<'knowledge-documents.get'>, ResponseOf<'knowledge-documents.get'>>('knowledge-documents.get', routes['knowledge-documents.get'], request, options),
  ingest: (request: RequestOf<'knowledge-documents.ingest'>, options?: CallOptions) => invoke<RequestOf<'knowledge-documents.ingest'>, ResponseOf<'knowledge-documents.ingest'>>('knowledge-documents.ingest', routes['knowledge-documents.ingest'], request, options),
  list: (request: RequestOf<'knowledge-documents.list'>, options?: CallOptions) => invoke<RequestOf<'knowledge-documents.list'>, ResponseOf<'knowledge-documents.list'>>('knowledge-documents.list', routes['knowledge-documents.list'], request, options),
  query: (request: RequestOf<'knowledge-documents.query'>, options?: CallOptions) => invoke<RequestOf<'knowledge-documents.query'>, ResponseOf<'knowledge-documents.query'>>('knowledge-documents.query', routes['knowledge-documents.query'], request, options),
  reindex: (request: RequestOf<'knowledge-documents.reindex'>, options?: CallOptions) => invoke<RequestOf<'knowledge-documents.reindex'>, ResponseOf<'knowledge-documents.reindex'>>('knowledge-documents.reindex', routes['knowledge-documents.reindex'], request, options),
  search: (request: RequestOf<'knowledge-documents.search'>, options?: CallOptions) => invoke<RequestOf<'knowledge-documents.search'>, ResponseOf<'knowledge-documents.search'>>('knowledge-documents.search', routes['knowledge-documents.search'], request, options),
}

/** 资源 `login-bans` 的操作 */
export const loginBans = {
  lift: (request: RequestOf<'login-bans.lift'>, options?: CallOptions) => invoke<RequestOf<'login-bans.lift'>, ResponseOf<'login-bans.lift'>>('login-bans.lift', routes['login-bans.lift'], request, options),
  list: (request: RequestOf<'login-bans.list'>, options?: CallOptions) => invoke<RequestOf<'login-bans.list'>, ResponseOf<'login-bans.list'>>('login-bans.list', routes['login-bans.list'], request, options),
}

/** 资源 `login-logs` 的操作 */
export const loginLogs = {
  get: (request: RequestOf<'login-logs.get'>, options?: CallOptions) => invoke<RequestOf<'login-logs.get'>, ResponseOf<'login-logs.get'>>('login-logs.get', routes['login-logs.get'], request, options),
  list: (request: RequestOf<'login-logs.list'>, options?: CallOptions) => invoke<RequestOf<'login-logs.list'>, ResponseOf<'login-logs.list'>>('login-logs.list', routes['login-logs.list'], request, options),
}

/** 资源 `mcp-servers` 的操作 */
export const mcpServers = {
  create: (request: RequestOf<'mcp-servers.create'>, options?: CallOptions) => invoke<RequestOf<'mcp-servers.create'>, ResponseOf<'mcp-servers.create'>>('mcp-servers.create', routes['mcp-servers.create'], request, options),
  delete: (request: RequestOf<'mcp-servers.delete'>, options?: CallOptions) => invoke<RequestOf<'mcp-servers.delete'>, ResponseOf<'mcp-servers.delete'>>('mcp-servers.delete', routes['mcp-servers.delete'], request, options),
  get: (request: RequestOf<'mcp-servers.get'>, options?: CallOptions) => invoke<RequestOf<'mcp-servers.get'>, ResponseOf<'mcp-servers.get'>>('mcp-servers.get', routes['mcp-servers.get'], request, options),
  list: (request: RequestOf<'mcp-servers.list'>, options?: CallOptions) => invoke<RequestOf<'mcp-servers.list'>, ResponseOf<'mcp-servers.list'>>('mcp-servers.list', routes['mcp-servers.list'], request, options),
  setStatus: (request: RequestOf<'mcp-servers.set-status'>, options?: CallOptions) => invoke<RequestOf<'mcp-servers.set-status'>, ResponseOf<'mcp-servers.set-status'>>('mcp-servers.set-status', routes['mcp-servers.set-status'], request, options),
  sync: (request: RequestOf<'mcp-servers.sync'>, options?: CallOptions) => invoke<RequestOf<'mcp-servers.sync'>, ResponseOf<'mcp-servers.sync'>>('mcp-servers.sync', routes['mcp-servers.sync'], request, options),
  test: (request: RequestOf<'mcp-servers.test'>, options?: CallOptions) => invoke<RequestOf<'mcp-servers.test'>, ResponseOf<'mcp-servers.test'>>('mcp-servers.test', routes['mcp-servers.test'], request, options),
  update: (request: RequestOf<'mcp-servers.update'>, options?: CallOptions) => invoke<RequestOf<'mcp-servers.update'>, ResponseOf<'mcp-servers.update'>>('mcp-servers.update', routes['mcp-servers.update'], request, options),
}

/** 资源 `mcp-tools` 的操作 */
export const mcpTools = {
  list: (request: RequestOf<'mcp-tools.list'>, options?: CallOptions) => invoke<RequestOf<'mcp-tools.list'>, ResponseOf<'mcp-tools.list'>>('mcp-tools.list', routes['mcp-tools.list'], request, options),
  setApproval: (request: RequestOf<'mcp-tools.set-approval'>, options?: CallOptions) => invoke<RequestOf<'mcp-tools.set-approval'>, ResponseOf<'mcp-tools.set-approval'>>('mcp-tools.set-approval', routes['mcp-tools.set-approval'], request, options),
}

/** 资源 `memberships` 的操作 */
export const memberships = {
  create: (request: RequestOf<'memberships.create'>, options?: CallOptions) => invoke<RequestOf<'memberships.create'>, ResponseOf<'memberships.create'>>('memberships.create', routes['memberships.create'], request, options),
  delete: (request: RequestOf<'memberships.delete'>, options?: CallOptions) => invoke<RequestOf<'memberships.delete'>, ResponseOf<'memberships.delete'>>('memberships.delete', routes['memberships.delete'], request, options),
  list: (request: RequestOf<'memberships.list'>, options?: CallOptions) => invoke<RequestOf<'memberships.list'>, ResponseOf<'memberships.list'>>('memberships.list', routes['memberships.list'], request, options),
  update: (request: RequestOf<'memberships.update'>, options?: CallOptions) => invoke<RequestOf<'memberships.update'>, ResponseOf<'memberships.update'>>('memberships.update', routes['memberships.update'], request, options),
}

/** 资源 `menus` 的操作 */
export const menus = {
  create: (request: RequestOf<'menus.create'>, options?: CallOptions) => invoke<RequestOf<'menus.create'>, ResponseOf<'menus.create'>>('menus.create', routes['menus.create'], request, options),
  delete: (request: RequestOf<'menus.delete'>, options?: CallOptions) => invoke<RequestOf<'menus.delete'>, ResponseOf<'menus.delete'>>('menus.delete', routes['menus.delete'], request, options),
  get: (request: RequestOf<'menus.get'>, options?: CallOptions) => invoke<RequestOf<'menus.get'>, ResponseOf<'menus.get'>>('menus.get', routes['menus.get'], request, options),
  list: (request: RequestOf<'menus.list'>, options?: CallOptions) => invoke<RequestOf<'menus.list'>, ResponseOf<'menus.list'>>('menus.list', routes['menus.list'], request, options),
  reset: (request: RequestOf<'menus.reset'>, options?: CallOptions) => invoke<RequestOf<'menus.reset'>, ResponseOf<'menus.reset'>>('menus.reset', routes['menus.reset'], request, options),
  setStatus: (request: RequestOf<'menus.set-status'>, options?: CallOptions) => invoke<RequestOf<'menus.set-status'>, ResponseOf<'menus.set-status'>>('menus.set-status', routes['menus.set-status'], request, options),
  update: (request: RequestOf<'menus.update'>, options?: CallOptions) => invoke<RequestOf<'menus.update'>, ResponseOf<'menus.update'>>('menus.update', routes['menus.update'], request, options),
}

/** 资源 `message-templates` 的操作 */
export const messageTemplates = {
  create: (request: RequestOf<'message-templates.create'>, options?: CallOptions) => invoke<RequestOf<'message-templates.create'>, ResponseOf<'message-templates.create'>>('message-templates.create', routes['message-templates.create'], request, options),
  delete: (request: RequestOf<'message-templates.delete'>, options?: CallOptions) => invoke<RequestOf<'message-templates.delete'>, ResponseOf<'message-templates.delete'>>('message-templates.delete', routes['message-templates.delete'], request, options),
  get: (request: RequestOf<'message-templates.get'>, options?: CallOptions) => invoke<RequestOf<'message-templates.get'>, ResponseOf<'message-templates.get'>>('message-templates.get', routes['message-templates.get'], request, options),
  list: (request: RequestOf<'message-templates.list'>, options?: CallOptions) => invoke<RequestOf<'message-templates.list'>, ResponseOf<'message-templates.list'>>('message-templates.list', routes['message-templates.list'], request, options),
  update: (request: RequestOf<'message-templates.update'>, options?: CallOptions) => invoke<RequestOf<'message-templates.update'>, ResponseOf<'message-templates.update'>>('message-templates.update', routes['message-templates.update'], request, options),
}

/** 资源 `migrations` 的操作 */
export const migrations = {
  get: (request: RequestOf<'migrations.get'>, options?: CallOptions) => invoke<RequestOf<'migrations.get'>, ResponseOf<'migrations.get'>>('migrations.get', routes['migrations.get'], request, options),
  list: (request: RequestOf<'migrations.list'>, options?: CallOptions) => invoke<RequestOf<'migrations.list'>, ResponseOf<'migrations.list'>>('migrations.list', routes['migrations.list'], request, options),
}

/** 资源 `my-activity` 的操作 */
export const myActivity = {
  summary: (request: RequestOf<'my-activity.summary'>, options?: CallOptions) => invoke<RequestOf<'my-activity.summary'>, ResponseOf<'my-activity.summary'>>('my-activity.summary', routes['my-activity.summary'], request, options),
}

/** 资源 `my-api-credentials` 的操作 */
export const myApiCredentials = {
  create: (request: RequestOf<'my-api-credentials.create'>, options?: CallOptions) => invoke<RequestOf<'my-api-credentials.create'>, ResponseOf<'my-api-credentials.create'>>('my-api-credentials.create', routes['my-api-credentials.create'], request, options),
  delete: (request: RequestOf<'my-api-credentials.delete'>, options?: CallOptions) => invoke<RequestOf<'my-api-credentials.delete'>, ResponseOf<'my-api-credentials.delete'>>('my-api-credentials.delete', routes['my-api-credentials.delete'], request, options),
  list: (request: RequestOf<'my-api-credentials.list'>, options?: CallOptions) => invoke<RequestOf<'my-api-credentials.list'>, ResponseOf<'my-api-credentials.list'>>('my-api-credentials.list', routes['my-api-credentials.list'], request, options),
  rotateSecret: (request: RequestOf<'my-api-credentials.rotate-secret'>, options?: CallOptions) => invoke<RequestOf<'my-api-credentials.rotate-secret'>, ResponseOf<'my-api-credentials.rotate-secret'>>('my-api-credentials.rotate-secret', routes['my-api-credentials.rotate-secret'], request, options),
  settings: (request: RequestOf<'my-api-credentials.settings'>, options?: CallOptions) => invoke<RequestOf<'my-api-credentials.settings'>, ResponseOf<'my-api-credentials.settings'>>('my-api-credentials.settings', routes['my-api-credentials.settings'], request, options),
  update: (request: RequestOf<'my-api-credentials.update'>, options?: CallOptions) => invoke<RequestOf<'my-api-credentials.update'>, ResponseOf<'my-api-credentials.update'>>('my-api-credentials.update', routes['my-api-credentials.update'], request, options),
  updateSettings: (request: RequestOf<'my-api-credentials.update-settings'>, options?: CallOptions) => invoke<RequestOf<'my-api-credentials.update-settings'>, ResponseOf<'my-api-credentials.update-settings'>>('my-api-credentials.update-settings', routes['my-api-credentials.update-settings'], request, options),
}

/** 资源 `my-login-logs` 的操作 */
export const myLoginLogs = {
  list: (request: RequestOf<'my-login-logs.list'>, options?: CallOptions) => invoke<RequestOf<'my-login-logs.list'>, ResponseOf<'my-login-logs.list'>>('my-login-logs.list', routes['my-login-logs.list'], request, options),
}

/** 资源 `my-oauth-apps` 的操作 */
export const myOauthApps = {
  create: (request: RequestOf<'my-oauth-apps.create'>, options?: CallOptions) => invoke<RequestOf<'my-oauth-apps.create'>, ResponseOf<'my-oauth-apps.create'>>('my-oauth-apps.create', routes['my-oauth-apps.create'], request, options),
  delete: (request: RequestOf<'my-oauth-apps.delete'>, options?: CallOptions) => invoke<RequestOf<'my-oauth-apps.delete'>, ResponseOf<'my-oauth-apps.delete'>>('my-oauth-apps.delete', routes['my-oauth-apps.delete'], request, options),
  get: (request: RequestOf<'my-oauth-apps.get'>, options?: CallOptions) => invoke<RequestOf<'my-oauth-apps.get'>, ResponseOf<'my-oauth-apps.get'>>('my-oauth-apps.get', routes['my-oauth-apps.get'], request, options),
  list: (request: RequestOf<'my-oauth-apps.list'>, options?: CallOptions) => invoke<RequestOf<'my-oauth-apps.list'>, ResponseOf<'my-oauth-apps.list'>>('my-oauth-apps.list', routes['my-oauth-apps.list'], request, options),
  resetSecret: (request: RequestOf<'my-oauth-apps.reset-secret'>, options?: CallOptions) => invoke<RequestOf<'my-oauth-apps.reset-secret'>, ResponseOf<'my-oauth-apps.reset-secret'>>('my-oauth-apps.reset-secret', routes['my-oauth-apps.reset-secret'], request, options),
  update: (request: RequestOf<'my-oauth-apps.update'>, options?: CallOptions) => invoke<RequestOf<'my-oauth-apps.update'>, ResponseOf<'my-oauth-apps.update'>>('my-oauth-apps.update', routes['my-oauth-apps.update'], request, options),
}

/** 资源 `my-passkeys` 的操作 */
export const myPasskeys = {
  beginCreate: (request: RequestOf<'my-passkeys.begin-create'>, options?: CallOptions) => invoke<RequestOf<'my-passkeys.begin-create'>, ResponseOf<'my-passkeys.begin-create'>>('my-passkeys.begin-create', routes['my-passkeys.begin-create'], request, options),
  create: (request: RequestOf<'my-passkeys.create'>, options?: CallOptions) => invoke<RequestOf<'my-passkeys.create'>, ResponseOf<'my-passkeys.create'>>('my-passkeys.create', routes['my-passkeys.create'], request, options),
  delete: (request: RequestOf<'my-passkeys.delete'>, options?: CallOptions) => invoke<RequestOf<'my-passkeys.delete'>, ResponseOf<'my-passkeys.delete'>>('my-passkeys.delete', routes['my-passkeys.delete'], request, options),
  list: (request: RequestOf<'my-passkeys.list'>, options?: CallOptions) => invoke<RequestOf<'my-passkeys.list'>, ResponseOf<'my-passkeys.list'>>('my-passkeys.list', routes['my-passkeys.list'], request, options),
  update: (request: RequestOf<'my-passkeys.update'>, options?: CallOptions) => invoke<RequestOf<'my-passkeys.update'>, ResponseOf<'my-passkeys.update'>>('my-passkeys.update', routes['my-passkeys.update'], request, options),
}

/** 资源 `my-trusted-devices` 的操作 */
export const myTrustedDevices = {
  delete: (request: RequestOf<'my-trusted-devices.delete'>, options?: CallOptions) => invoke<RequestOf<'my-trusted-devices.delete'>, ResponseOf<'my-trusted-devices.delete'>>('my-trusted-devices.delete', routes['my-trusted-devices.delete'], request, options),
  list: (request: RequestOf<'my-trusted-devices.list'>, options?: CallOptions) => invoke<RequestOf<'my-trusted-devices.list'>, ResponseOf<'my-trusted-devices.list'>>('my-trusted-devices.list', routes['my-trusted-devices.list'], request, options),
}

/** 资源 `my-webhook-subscriptions` 的操作 */
export const myWebhookSubscriptions = {
  create: (request: RequestOf<'my-webhook-subscriptions.create'>, options?: CallOptions) => invoke<RequestOf<'my-webhook-subscriptions.create'>, ResponseOf<'my-webhook-subscriptions.create'>>('my-webhook-subscriptions.create', routes['my-webhook-subscriptions.create'], request, options),
  delete: (request: RequestOf<'my-webhook-subscriptions.delete'>, options?: CallOptions) => invoke<RequestOf<'my-webhook-subscriptions.delete'>, ResponseOf<'my-webhook-subscriptions.delete'>>('my-webhook-subscriptions.delete', routes['my-webhook-subscriptions.delete'], request, options),
  get: (request: RequestOf<'my-webhook-subscriptions.get'>, options?: CallOptions) => invoke<RequestOf<'my-webhook-subscriptions.get'>, ResponseOf<'my-webhook-subscriptions.get'>>('my-webhook-subscriptions.get', routes['my-webhook-subscriptions.get'], request, options),
  list: (request: RequestOf<'my-webhook-subscriptions.list'>, options?: CallOptions) => invoke<RequestOf<'my-webhook-subscriptions.list'>, ResponseOf<'my-webhook-subscriptions.list'>>('my-webhook-subscriptions.list', routes['my-webhook-subscriptions.list'], request, options),
  resetSecret: (request: RequestOf<'my-webhook-subscriptions.reset-secret'>, options?: CallOptions) => invoke<RequestOf<'my-webhook-subscriptions.reset-secret'>, ResponseOf<'my-webhook-subscriptions.reset-secret'>>('my-webhook-subscriptions.reset-secret', routes['my-webhook-subscriptions.reset-secret'], request, options),
  setStatus: (request: RequestOf<'my-webhook-subscriptions.set-status'>, options?: CallOptions) => invoke<RequestOf<'my-webhook-subscriptions.set-status'>, ResponseOf<'my-webhook-subscriptions.set-status'>>('my-webhook-subscriptions.set-status', routes['my-webhook-subscriptions.set-status'], request, options),
  update: (request: RequestOf<'my-webhook-subscriptions.update'>, options?: CallOptions) => invoke<RequestOf<'my-webhook-subscriptions.update'>, ResponseOf<'my-webhook-subscriptions.update'>>('my-webhook-subscriptions.update', routes['my-webhook-subscriptions.update'], request, options),
}

/** 资源 `my-workflow-delegations` 的操作 */
export const myWorkflowDelegations = {
  create: (request: RequestOf<'my-workflow-delegations.create'>, options?: CallOptions) => invoke<RequestOf<'my-workflow-delegations.create'>, ResponseOf<'my-workflow-delegations.create'>>('my-workflow-delegations.create', routes['my-workflow-delegations.create'], request, options),
  delete: (request: RequestOf<'my-workflow-delegations.delete'>, options?: CallOptions) => invoke<RequestOf<'my-workflow-delegations.delete'>, ResponseOf<'my-workflow-delegations.delete'>>('my-workflow-delegations.delete', routes['my-workflow-delegations.delete'], request, options),
  list: (request: RequestOf<'my-workflow-delegations.list'>, options?: CallOptions) => invoke<RequestOf<'my-workflow-delegations.list'>, ResponseOf<'my-workflow-delegations.list'>>('my-workflow-delegations.list', routes['my-workflow-delegations.list'], request, options),
  update: (request: RequestOf<'my-workflow-delegations.update'>, options?: CallOptions) => invoke<RequestOf<'my-workflow-delegations.update'>, ResponseOf<'my-workflow-delegations.update'>>('my-workflow-delegations.update', routes['my-workflow-delegations.update'], request, options),
}

/** 资源 `my-workflow-opinions` 的操作 */
export const myWorkflowOpinions = {
  create: (request: RequestOf<'my-workflow-opinions.create'>, options?: CallOptions) => invoke<RequestOf<'my-workflow-opinions.create'>, ResponseOf<'my-workflow-opinions.create'>>('my-workflow-opinions.create', routes['my-workflow-opinions.create'], request, options),
  delete: (request: RequestOf<'my-workflow-opinions.delete'>, options?: CallOptions) => invoke<RequestOf<'my-workflow-opinions.delete'>, ResponseOf<'my-workflow-opinions.delete'>>('my-workflow-opinions.delete', routes['my-workflow-opinions.delete'], request, options),
  list: (request: RequestOf<'my-workflow-opinions.list'>, options?: CallOptions) => invoke<RequestOf<'my-workflow-opinions.list'>, ResponseOf<'my-workflow-opinions.list'>>('my-workflow-opinions.list', routes['my-workflow-opinions.list'], request, options),
  update: (request: RequestOf<'my-workflow-opinions.update'>, options?: CallOptions) => invoke<RequestOf<'my-workflow-opinions.update'>, ResponseOf<'my-workflow-opinions.update'>>('my-workflow-opinions.update', routes['my-workflow-opinions.update'], request, options),
}

/** 资源 `notifications` 的操作 */
export const notifications = {
  create: (request: RequestOf<'notifications.create'>, options?: CallOptions) => invoke<RequestOf<'notifications.create'>, ResponseOf<'notifications.create'>>('notifications.create', routes['notifications.create'], request, options),
  delete: (request: RequestOf<'notifications.delete'>, options?: CallOptions) => invoke<RequestOf<'notifications.delete'>, ResponseOf<'notifications.delete'>>('notifications.delete', routes['notifications.delete'], request, options),
  get: (request: RequestOf<'notifications.get'>, options?: CallOptions) => invoke<RequestOf<'notifications.get'>, ResponseOf<'notifications.get'>>('notifications.get', routes['notifications.get'], request, options),
  list: (request: RequestOf<'notifications.list'>, options?: CallOptions) => invoke<RequestOf<'notifications.list'>, ResponseOf<'notifications.list'>>('notifications.list', routes['notifications.list'], request, options),
  publish: (request: RequestOf<'notifications.publish'>, options?: CallOptions) => invoke<RequestOf<'notifications.publish'>, ResponseOf<'notifications.publish'>>('notifications.publish', routes['notifications.publish'], request, options),
  readStats: (request: RequestOf<'notifications.read-stats'>, options?: CallOptions) => invoke<RequestOf<'notifications.read-stats'>, ResponseOf<'notifications.read-stats'>>('notifications.read-stats', routes['notifications.read-stats'], request, options),
  recipients: (request: RequestOf<'notifications.recipients'>, options?: CallOptions) => invoke<RequestOf<'notifications.recipients'>, ResponseOf<'notifications.recipients'>>('notifications.recipients', routes['notifications.recipients'], request, options),
  redeliver: (request: RequestOf<'notifications.redeliver'>, options?: CallOptions) => invoke<RequestOf<'notifications.redeliver'>, ResponseOf<'notifications.redeliver'>>('notifications.redeliver', routes['notifications.redeliver'], request, options),
  remind: (request: RequestOf<'notifications.remind'>, options?: CallOptions) => invoke<RequestOf<'notifications.remind'>, ResponseOf<'notifications.remind'>>('notifications.remind', routes['notifications.remind'], request, options),
  tenantDeliveries: (request: RequestOf<'notifications.tenant-deliveries'>, options?: CallOptions) => invoke<RequestOf<'notifications.tenant-deliveries'>, ResponseOf<'notifications.tenant-deliveries'>>('notifications.tenant-deliveries', routes['notifications.tenant-deliveries'], request, options),
  update: (request: RequestOf<'notifications.update'>, options?: CallOptions) => invoke<RequestOf<'notifications.update'>, ResponseOf<'notifications.update'>>('notifications.update', routes['notifications.update'], request, options),
}

/** 资源 `numbering-rules` 的操作 */
export const numberingRules = {
  allocations: (request: RequestOf<'numbering-rules.allocations'>, options?: CallOptions) => invoke<RequestOf<'numbering-rules.allocations'>, ResponseOf<'numbering-rules.allocations'>>('numbering-rules.allocations', routes['numbering-rules.allocations'], request, options),
  create: (request: RequestOf<'numbering-rules.create'>, options?: CallOptions) => invoke<RequestOf<'numbering-rules.create'>, ResponseOf<'numbering-rules.create'>>('numbering-rules.create', routes['numbering-rules.create'], request, options),
  delete: (request: RequestOf<'numbering-rules.delete'>, options?: CallOptions) => invoke<RequestOf<'numbering-rules.delete'>, ResponseOf<'numbering-rules.delete'>>('numbering-rules.delete', routes['numbering-rules.delete'], request, options),
  generate: (request: RequestOf<'numbering-rules.generate'>, options?: CallOptions) => invoke<RequestOf<'numbering-rules.generate'>, ResponseOf<'numbering-rules.generate'>>('numbering-rules.generate', routes['numbering-rules.generate'], request, options),
  get: (request: RequestOf<'numbering-rules.get'>, options?: CallOptions) => invoke<RequestOf<'numbering-rules.get'>, ResponseOf<'numbering-rules.get'>>('numbering-rules.get', routes['numbering-rules.get'], request, options),
  list: (request: RequestOf<'numbering-rules.list'>, options?: CallOptions) => invoke<RequestOf<'numbering-rules.list'>, ResponseOf<'numbering-rules.list'>>('numbering-rules.list', routes['numbering-rules.list'], request, options),
  preview: (request: RequestOf<'numbering-rules.preview'>, options?: CallOptions) => invoke<RequestOf<'numbering-rules.preview'>, ResponseOf<'numbering-rules.preview'>>('numbering-rules.preview', routes['numbering-rules.preview'], request, options),
  reset: (request: RequestOf<'numbering-rules.reset'>, options?: CallOptions) => invoke<RequestOf<'numbering-rules.reset'>, ResponseOf<'numbering-rules.reset'>>('numbering-rules.reset', routes['numbering-rules.reset'], request, options),
  update: (request: RequestOf<'numbering-rules.update'>, options?: CallOptions) => invoke<RequestOf<'numbering-rules.update'>, ResponseOf<'numbering-rules.update'>>('numbering-rules.update', routes['numbering-rules.update'], request, options),
}

/** 资源 `oauth-apps` 的操作 */
export const oauthApps = {
  create: (request: RequestOf<'oauth-apps.create'>, options?: CallOptions) => invoke<RequestOf<'oauth-apps.create'>, ResponseOf<'oauth-apps.create'>>('oauth-apps.create', routes['oauth-apps.create'], request, options),
  delete: (request: RequestOf<'oauth-apps.delete'>, options?: CallOptions) => invoke<RequestOf<'oauth-apps.delete'>, ResponseOf<'oauth-apps.delete'>>('oauth-apps.delete', routes['oauth-apps.delete'], request, options),
  get: (request: RequestOf<'oauth-apps.get'>, options?: CallOptions) => invoke<RequestOf<'oauth-apps.get'>, ResponseOf<'oauth-apps.get'>>('oauth-apps.get', routes['oauth-apps.get'], request, options),
  list: (request: RequestOf<'oauth-apps.list'>, options?: CallOptions) => invoke<RequestOf<'oauth-apps.list'>, ResponseOf<'oauth-apps.list'>>('oauth-apps.list', routes['oauth-apps.list'], request, options),
  resetSecret: (request: RequestOf<'oauth-apps.reset-secret'>, options?: CallOptions) => invoke<RequestOf<'oauth-apps.reset-secret'>, ResponseOf<'oauth-apps.reset-secret'>>('oauth-apps.reset-secret', routes['oauth-apps.reset-secret'], request, options),
  update: (request: RequestOf<'oauth-apps.update'>, options?: CallOptions) => invoke<RequestOf<'oauth-apps.update'>, ResponseOf<'oauth-apps.update'>>('oauth-apps.update', routes['oauth-apps.update'], request, options),
}

/** 资源 `oauth-consents` 的操作 */
export const oauthConsents = {
  approve: (request: RequestOf<'oauth-consents.approve'>, options?: CallOptions) => invoke<RequestOf<'oauth-consents.approve'>, ResponseOf<'oauth-consents.approve'>>('oauth-consents.approve', routes['oauth-consents.approve'], request, options),
  deny: (request: RequestOf<'oauth-consents.deny'>, options?: CallOptions) => invoke<RequestOf<'oauth-consents.deny'>, ResponseOf<'oauth-consents.deny'>>('oauth-consents.deny', routes['oauth-consents.deny'], request, options),
  list: (request: RequestOf<'oauth-consents.list'>, options?: CallOptions) => invoke<RequestOf<'oauth-consents.list'>, ResponseOf<'oauth-consents.list'>>('oauth-consents.list', routes['oauth-consents.list'], request, options),
  resolve: (request: RequestOf<'oauth-consents.resolve'>, options?: CallOptions) => invoke<RequestOf<'oauth-consents.resolve'>, ResponseOf<'oauth-consents.resolve'>>('oauth-consents.resolve', routes['oauth-consents.resolve'], request, options),
  revoke: (request: RequestOf<'oauth-consents.revoke'>, options?: CallOptions) => invoke<RequestOf<'oauth-consents.revoke'>, ResponseOf<'oauth-consents.revoke'>>('oauth-consents.revoke', routes['oauth-consents.revoke'], request, options),
}

/** 资源 `oauth-signing-keys` 的操作 */
export const oauthSigningKeys = {
  list: (request: RequestOf<'oauth-signing-keys.list'>, options?: CallOptions) => invoke<RequestOf<'oauth-signing-keys.list'>, ResponseOf<'oauth-signing-keys.list'>>('oauth-signing-keys.list', routes['oauth-signing-keys.list'], request, options),
  retire: (request: RequestOf<'oauth-signing-keys.retire'>, options?: CallOptions) => invoke<RequestOf<'oauth-signing-keys.retire'>, ResponseOf<'oauth-signing-keys.retire'>>('oauth-signing-keys.retire', routes['oauth-signing-keys.retire'], request, options),
  rotate: (request: RequestOf<'oauth-signing-keys.rotate'>, options?: CallOptions) => invoke<RequestOf<'oauth-signing-keys.rotate'>, ResponseOf<'oauth-signing-keys.rotate'>>('oauth-signing-keys.rotate', routes['oauth-signing-keys.rotate'], request, options),
}

/** 资源 `open-api-logs` 的操作 */
export const openApiLogs = {
  get: (request: RequestOf<'open-api-logs.get'>, options?: CallOptions) => invoke<RequestOf<'open-api-logs.get'>, ResponseOf<'open-api-logs.get'>>('open-api-logs.get', routes['open-api-logs.get'], request, options),
  list: (request: RequestOf<'open-api-logs.list'>, options?: CallOptions) => invoke<RequestOf<'open-api-logs.list'>, ResponseOf<'open-api-logs.list'>>('open-api-logs.list', routes['open-api-logs.list'], request, options),
}

/** 资源 `open` 的操作 */
export const open = {
  echo: (request: RequestOf<'open.echo'>, options?: CallOptions) => invoke<RequestOf<'open.echo'>, ResponseOf<'open.echo'>>('open.echo', routes['open.echo'], request, options),
  ping: (request: RequestOf<'open.ping'>, options?: CallOptions) => invoke<RequestOf<'open.ping'>, ResponseOf<'open.ping'>>('open.ping', routes['open.ping'], request, options),
}

/** 资源 `operation-logs` 的操作 */
export const operationLogs = {
  get: (request: RequestOf<'operation-logs.get'>, options?: CallOptions) => invoke<RequestOf<'operation-logs.get'>, ResponseOf<'operation-logs.get'>>('operation-logs.get', routes['operation-logs.get'], request, options),
  list: (request: RequestOf<'operation-logs.list'>, options?: CallOptions) => invoke<RequestOf<'operation-logs.list'>, ResponseOf<'operation-logs.list'>>('operation-logs.list', routes['operation-logs.list'], request, options),
}

/** 资源 `outbound-call-logs` 的操作 */
export const outboundCallLogs = {
  get: (request: RequestOf<'outbound-call-logs.get'>, options?: CallOptions) => invoke<RequestOf<'outbound-call-logs.get'>, ResponseOf<'outbound-call-logs.get'>>('outbound-call-logs.get', routes['outbound-call-logs.get'], request, options),
  list: (request: RequestOf<'outbound-call-logs.list'>, options?: CallOptions) => invoke<RequestOf<'outbound-call-logs.list'>, ResponseOf<'outbound-call-logs.list'>>('outbound-call-logs.list', routes['outbound-call-logs.list'], request, options),
}

/** 资源 `permission-change-logs` 的操作 */
export const permissionChangeLogs = {
  get: (request: RequestOf<'permission-change-logs.get'>, options?: CallOptions) => invoke<RequestOf<'permission-change-logs.get'>, ResponseOf<'permission-change-logs.get'>>('permission-change-logs.get', routes['permission-change-logs.get'], request, options),
  list: (request: RequestOf<'permission-change-logs.list'>, options?: CallOptions) => invoke<RequestOf<'permission-change-logs.list'>, ResponseOf<'permission-change-logs.list'>>('permission-change-logs.list', routes['permission-change-logs.list'], request, options),
}

/** 资源 `permission-conditions` 的操作 */
export const permissionConditions = {
  attributes: (request: RequestOf<'permission-conditions.attributes'>, options?: CallOptions) => invoke<RequestOf<'permission-conditions.attributes'>, ResponseOf<'permission-conditions.attributes'>>('permission-conditions.attributes', routes['permission-conditions.attributes'], request, options),
  batchTrial: (request: RequestOf<'permission-conditions.batch-trial'>, options?: CallOptions) => invoke<RequestOf<'permission-conditions.batch-trial'>, ResponseOf<'permission-conditions.batch-trial'>>('permission-conditions.batch-trial', routes['permission-conditions.batch-trial'], request, options),
  create: (request: RequestOf<'permission-conditions.create'>, options?: CallOptions) => invoke<RequestOf<'permission-conditions.create'>, ResponseOf<'permission-conditions.create'>>('permission-conditions.create', routes['permission-conditions.create'], request, options),
  delete: (request: RequestOf<'permission-conditions.delete'>, options?: CallOptions) => invoke<RequestOf<'permission-conditions.delete'>, ResponseOf<'permission-conditions.delete'>>('permission-conditions.delete', routes['permission-conditions.delete'], request, options),
  inventory: (request: RequestOf<'permission-conditions.inventory'>, options?: CallOptions) => invoke<RequestOf<'permission-conditions.inventory'>, ResponseOf<'permission-conditions.inventory'>>('permission-conditions.inventory', routes['permission-conditions.inventory'], request, options),
  list: (request: RequestOf<'permission-conditions.list'>, options?: CallOptions) => invoke<RequestOf<'permission-conditions.list'>, ResponseOf<'permission-conditions.list'>>('permission-conditions.list', routes['permission-conditions.list'], request, options),
  trial: (request: RequestOf<'permission-conditions.trial'>, options?: CallOptions) => invoke<RequestOf<'permission-conditions.trial'>, ResponseOf<'permission-conditions.trial'>>('permission-conditions.trial', routes['permission-conditions.trial'], request, options),
  update: (request: RequestOf<'permission-conditions.update'>, options?: CallOptions) => invoke<RequestOf<'permission-conditions.update'>, ResponseOf<'permission-conditions.update'>>('permission-conditions.update', routes['permission-conditions.update'], request, options),
}

/** 资源 `permission-requests` 的操作 */
export const permissionRequests = {
  candidates: (request: RequestOf<'permission-requests.candidates'>, options?: CallOptions) => invoke<RequestOf<'permission-requests.candidates'>, ResponseOf<'permission-requests.candidates'>>('permission-requests.candidates', routes['permission-requests.candidates'], request, options),
  create: (request: RequestOf<'permission-requests.create'>, options?: CallOptions) => invoke<RequestOf<'permission-requests.create'>, ResponseOf<'permission-requests.create'>>('permission-requests.create', routes['permission-requests.create'], request, options),
  get: (request: RequestOf<'permission-requests.get'>, options?: CallOptions) => invoke<RequestOf<'permission-requests.get'>, ResponseOf<'permission-requests.get'>>('permission-requests.get', routes['permission-requests.get'], request, options),
  list: (request: RequestOf<'permission-requests.list'>, options?: CallOptions) => invoke<RequestOf<'permission-requests.list'>, ResponseOf<'permission-requests.list'>>('permission-requests.list', routes['permission-requests.list'], request, options),
  setStatus: (request: RequestOf<'permission-requests.set-status'>, options?: CallOptions) => invoke<RequestOf<'permission-requests.set-status'>, ResponseOf<'permission-requests.set-status'>>('permission-requests.set-status', routes['permission-requests.set-status'], request, options),
  update: (request: RequestOf<'permission-requests.update'>, options?: CallOptions) => invoke<RequestOf<'permission-requests.update'>, ResponseOf<'permission-requests.update'>>('permission-requests.update', routes['permission-requests.update'], request, options),
  withdraw: (request: RequestOf<'permission-requests.withdraw'>, options?: CallOptions) => invoke<RequestOf<'permission-requests.withdraw'>, ResponseOf<'permission-requests.withdraw'>>('permission-requests.withdraw', routes['permission-requests.withdraw'], request, options),
}

/** 资源 `permissions` 的操作 */
export const permissions = {
  list: (request: RequestOf<'permissions.list'>, options?: CallOptions) => invoke<RequestOf<'permissions.list'>, ResponseOf<'permissions.list'>>('permissions.list', routes['permissions.list'], request, options),
}

/** 资源 `plugin-approvals` 的操作 */
export const pluginApprovals = {
  start: (request: RequestOf<'plugin-approvals.start'>, options?: CallOptions) => invoke<RequestOf<'plugin-approvals.start'>, ResponseOf<'plugin-approvals.start'>>('plugin-approvals.start', routes['plugin-approvals.start'], request, options),
  withdraw: (request: RequestOf<'plugin-approvals.withdraw'>, options?: CallOptions) => invoke<RequestOf<'plugin-approvals.withdraw'>, ResponseOf<'plugin-approvals.withdraw'>>('plugin-approvals.withdraw', routes['plugin-approvals.withdraw'], request, options),
}

/** 资源 `plugin-views` 的操作 */
export const pluginViews = {
  list: (request: RequestOf<'plugin-views.list'>, options?: CallOptions) => invoke<RequestOf<'plugin-views.list'>, ResponseOf<'plugin-views.list'>>('plugin-views.list', routes['plugin-views.list'], request, options),
}

/** 资源 `plugins` 的操作 */
export const plugins = {
  delete: (request: RequestOf<'plugins.delete'>, options?: CallOptions) => invoke<RequestOf<'plugins.delete'>, ResponseOf<'plugins.delete'>>('plugins.delete', routes['plugins.delete'], request, options),
  deletePreview: (request: RequestOf<'plugins.delete-preview'>, options?: CallOptions) => invoke<RequestOf<'plugins.delete-preview'>, ResponseOf<'plugins.delete-preview'>>('plugins.delete-preview', routes['plugins.delete-preview'], request, options),
  disable: (request: RequestOf<'plugins.disable'>, options?: CallOptions) => invoke<RequestOf<'plugins.disable'>, ResponseOf<'plugins.disable'>>('plugins.disable', routes['plugins.disable'], request, options),
  enable: (request: RequestOf<'plugins.enable'>, options?: CallOptions) => invoke<RequestOf<'plugins.enable'>, ResponseOf<'plugins.enable'>>('plugins.enable', routes['plugins.enable'], request, options),
  get: (request: RequestOf<'plugins.get'>, options?: CallOptions) => invoke<RequestOf<'plugins.get'>, ResponseOf<'plugins.get'>>('plugins.get', routes['plugins.get'], request, options),
  grant: (request: RequestOf<'plugins.grant'>, options?: CallOptions) => invoke<RequestOf<'plugins.grant'>, ResponseOf<'plugins.grant'>>('plugins.grant', routes['plugins.grant'], request, options),
  inspect: (request: RequestOf<'plugins.inspect'>, options?: CallOptions) => invoke<RequestOf<'plugins.inspect'>, ResponseOf<'plugins.inspect'>>('plugins.inspect', routes['plugins.inspect'], request, options),
  install: (request: RequestOf<'plugins.install'>, options?: CallOptions) => invoke<RequestOf<'plugins.install'>, ResponseOf<'plugins.install'>>('plugins.install', routes['plugins.install'], request, options),
  list: (request: RequestOf<'plugins.list'>, options?: CallOptions) => invoke<RequestOf<'plugins.list'>, ResponseOf<'plugins.list'>>('plugins.list', routes['plugins.list'], request, options),
  rollback: (request: RequestOf<'plugins.rollback'>, options?: CallOptions) => invoke<RequestOf<'plugins.rollback'>, ResponseOf<'plugins.rollback'>>('plugins.rollback', routes['plugins.rollback'], request, options),
  status: (request: RequestOf<'plugins.status'>, options?: CallOptions) => invoke<RequestOf<'plugins.status'>, ResponseOf<'plugins.status'>>('plugins.status', routes['plugins.status'], request, options),
  upgrade: (request: RequestOf<'plugins.upgrade'>, options?: CallOptions) => invoke<RequestOf<'plugins.upgrade'>, ResponseOf<'plugins.upgrade'>>('plugins.upgrade', routes['plugins.upgrade'], request, options),
}

/** 资源 `policies` 的操作 */
export const policies = {
  attributes: (request: RequestOf<'policies.attributes'>, options?: CallOptions) => invoke<RequestOf<'policies.attributes'>, ResponseOf<'policies.attributes'>>('policies.attributes', routes['policies.attributes'], request, options),
  create: (request: RequestOf<'policies.create'>, options?: CallOptions) => invoke<RequestOf<'policies.create'>, ResponseOf<'policies.create'>>('policies.create', routes['policies.create'], request, options),
  delete: (request: RequestOf<'policies.delete'>, options?: CallOptions) => invoke<RequestOf<'policies.delete'>, ResponseOf<'policies.delete'>>('policies.delete', routes['policies.delete'], request, options),
  get: (request: RequestOf<'policies.get'>, options?: CallOptions) => invoke<RequestOf<'policies.get'>, ResponseOf<'policies.get'>>('policies.get', routes['policies.get'], request, options),
  list: (request: RequestOf<'policies.list'>, options?: CallOptions) => invoke<RequestOf<'policies.list'>, ResponseOf<'policies.list'>>('policies.list', routes['policies.list'], request, options),
  setAction: (request: RequestOf<'policies.set-action'>, options?: CallOptions) => invoke<RequestOf<'policies.set-action'>, ResponseOf<'policies.set-action'>>('policies.set-action', routes['policies.set-action'], request, options),
  setStatus: (request: RequestOf<'policies.set-status'>, options?: CallOptions) => invoke<RequestOf<'policies.set-status'>, ResponseOf<'policies.set-status'>>('policies.set-status', routes['policies.set-status'], request, options),
  templates: (request: RequestOf<'policies.templates'>, options?: CallOptions) => invoke<RequestOf<'policies.templates'>, ResponseOf<'policies.templates'>>('policies.templates', routes['policies.templates'], request, options),
  trial: (request: RequestOf<'policies.trial'>, options?: CallOptions) => invoke<RequestOf<'policies.trial'>, ResponseOf<'policies.trial'>>('policies.trial', routes['policies.trial'], request, options),
  update: (request: RequestOf<'policies.update'>, options?: CallOptions) => invoke<RequestOf<'policies.update'>, ResponseOf<'policies.update'>>('policies.update', routes['policies.update'], request, options),
}

/** 资源 `positions` 的操作 */
export const positions = {
  create: (request: RequestOf<'positions.create'>, options?: CallOptions) => invoke<RequestOf<'positions.create'>, ResponseOf<'positions.create'>>('positions.create', routes['positions.create'], request, options),
  delete: (request: RequestOf<'positions.delete'>, options?: CallOptions) => invoke<RequestOf<'positions.delete'>, ResponseOf<'positions.delete'>>('positions.delete', routes['positions.delete'], request, options),
  get: (request: RequestOf<'positions.get'>, options?: CallOptions) => invoke<RequestOf<'positions.get'>, ResponseOf<'positions.get'>>('positions.get', routes['positions.get'], request, options),
  list: (request: RequestOf<'positions.list'>, options?: CallOptions) => invoke<RequestOf<'positions.list'>, ResponseOf<'positions.list'>>('positions.list', routes['positions.list'], request, options),
  update: (request: RequestOf<'positions.update'>, options?: CallOptions) => invoke<RequestOf<'positions.update'>, ResponseOf<'positions.update'>>('positions.update', routes['positions.update'], request, options),
}

/** 资源 `print-data-sources` 的操作 */
export const printDataSources = {
  list: (request: RequestOf<'print-data-sources.list'>, options?: CallOptions) => invoke<RequestOf<'print-data-sources.list'>, ResponseOf<'print-data-sources.list'>>('print-data-sources.list', routes['print-data-sources.list'], request, options),
}

/** 资源 `print-templates` 的操作 */
export const printTemplates = {
  create: (request: RequestOf<'print-templates.create'>, options?: CallOptions) => invoke<RequestOf<'print-templates.create'>, ResponseOf<'print-templates.create'>>('print-templates.create', routes['print-templates.create'], request, options),
  delete: (request: RequestOf<'print-templates.delete'>, options?: CallOptions) => invoke<RequestOf<'print-templates.delete'>, ResponseOf<'print-templates.delete'>>('print-templates.delete', routes['print-templates.delete'], request, options),
  get: (request: RequestOf<'print-templates.get'>, options?: CallOptions) => invoke<RequestOf<'print-templates.get'>, ResponseOf<'print-templates.get'>>('print-templates.get', routes['print-templates.get'], request, options),
  list: (request: RequestOf<'print-templates.list'>, options?: CallOptions) => invoke<RequestOf<'print-templates.list'>, ResponseOf<'print-templates.list'>>('print-templates.list', routes['print-templates.list'], request, options),
  resolve: (request: RequestOf<'print-templates.resolve'>, options?: CallOptions) => invoke<RequestOf<'print-templates.resolve'>, ResponseOf<'print-templates.resolve'>>('print-templates.resolve', routes['print-templates.resolve'], request, options),
  setStatus: (request: RequestOf<'print-templates.set-status'>, options?: CallOptions) => invoke<RequestOf<'print-templates.set-status'>, ResponseOf<'print-templates.set-status'>>('print-templates.set-status', routes['print-templates.set-status'], request, options),
  update: (request: RequestOf<'print-templates.update'>, options?: CallOptions) => invoke<RequestOf<'print-templates.update'>, ResponseOf<'print-templates.update'>>('print-templates.update', routes['print-templates.update'], request, options),
}

/** 资源 `profile` 的操作 */
export const profile = {
  beginExternalBind: (request: RequestOf<'profile.begin-external-bind'>, options?: CallOptions) => invoke<RequestOf<'profile.begin-external-bind'>, ResponseOf<'profile.begin-external-bind'>>('profile.begin-external-bind', routes['profile.begin-external-bind'], request, options),
  changeContact: (request: RequestOf<'profile.change-contact'>, options?: CallOptions) => invoke<RequestOf<'profile.change-contact'>, ResponseOf<'profile.change-contact'>>('profile.change-contact', routes['profile.change-contact'], request, options),
  changePassword: (request: RequestOf<'profile.change-password'>, options?: CallOptions) => invoke<RequestOf<'profile.change-password'>, ResponseOf<'profile.change-password'>>('profile.change-password', routes['profile.change-password'], request, options),
  changeUsername: (request: RequestOf<'profile.change-username'>, options?: CallOptions) => invoke<RequestOf<'profile.change-username'>, ResponseOf<'profile.change-username'>>('profile.change-username', routes['profile.change-username'], request, options),
  deactivateAccount: (request: RequestOf<'profile.deactivate-account'>, options?: CallOptions) => invoke<RequestOf<'profile.deactivate-account'>, ResponseOf<'profile.deactivate-account'>>('profile.deactivate-account', routes['profile.deactivate-account'], request, options),
  deleteAccount: (request: RequestOf<'profile.delete-account'>, options?: CallOptions) => invoke<RequestOf<'profile.delete-account'>, ResponseOf<'profile.delete-account'>>('profile.delete-account', routes['profile.delete-account'], request, options),
  disableTwoFactor: (request: RequestOf<'profile.disable-two-factor'>, options?: CallOptions) => invoke<RequestOf<'profile.disable-two-factor'>, ResponseOf<'profile.disable-two-factor'>>('profile.disable-two-factor', routes['profile.disable-two-factor'], request, options),
  enableTwoFactor: (request: RequestOf<'profile.enable-two-factor'>, options?: CallOptions) => invoke<RequestOf<'profile.enable-two-factor'>, ResponseOf<'profile.enable-two-factor'>>('profile.enable-two-factor', routes['profile.enable-two-factor'], request, options),
  externalLogins: (request: RequestOf<'profile.external-logins'>, options?: CallOptions) => invoke<RequestOf<'profile.external-logins'>, ResponseOf<'profile.external-logins'>>('profile.external-logins', routes['profile.external-logins'], request, options),
  generateRecoveryCodes: (request: RequestOf<'profile.generate-recovery-codes'>, options?: CallOptions) => invoke<RequestOf<'profile.generate-recovery-codes'>, ResponseOf<'profile.generate-recovery-codes'>>('profile.generate-recovery-codes', routes['profile.generate-recovery-codes'], request, options),
  get: (request: RequestOf<'profile.get'>, options?: CallOptions) => invoke<RequestOf<'profile.get'>, ResponseOf<'profile.get'>>('profile.get', routes['profile.get'], request, options),
  linkExternal: (request: RequestOf<'profile.link-external'>, options?: CallOptions) => invoke<RequestOf<'profile.link-external'>, ResponseOf<'profile.link-external'>>('profile.link-external', routes['profile.link-external'], request, options),
  loginIpAllowList: (request: RequestOf<'profile.login-ip-allow-list'>, options?: CallOptions) => invoke<RequestOf<'profile.login-ip-allow-list'>, ResponseOf<'profile.login-ip-allow-list'>>('profile.login-ip-allow-list', routes['profile.login-ip-allow-list'], request, options),
  notificationPreference: (request: RequestOf<'profile.notification-preference'>, options?: CallOptions) => invoke<RequestOf<'profile.notification-preference'>, ResponseOf<'profile.notification-preference'>>('profile.notification-preference', routes['profile.notification-preference'], request, options),
  removeAvatar: (request: RequestOf<'profile.remove-avatar'>, options?: CallOptions) => invoke<RequestOf<'profile.remove-avatar'>, ResponseOf<'profile.remove-avatar'>>('profile.remove-avatar', routes['profile.remove-avatar'], request, options),
  revokeOtherSessions: (request: RequestOf<'profile.revoke-other-sessions'>, options?: CallOptions) => invoke<RequestOf<'profile.revoke-other-sessions'>, ResponseOf<'profile.revoke-other-sessions'>>('profile.revoke-other-sessions', routes['profile.revoke-other-sessions'], request, options),
  revokeSession: (request: RequestOf<'profile.revoke-session'>, options?: CallOptions) => invoke<RequestOf<'profile.revoke-session'>, ResponseOf<'profile.revoke-session'>>('profile.revoke-session', routes['profile.revoke-session'], request, options),
  secureAccount: (request: RequestOf<'profile.secure-account'>, options?: CallOptions) => invoke<RequestOf<'profile.secure-account'>, ResponseOf<'profile.secure-account'>>('profile.secure-account', routes['profile.secure-account'], request, options),
  sendChangeContactCode: (request: RequestOf<'profile.send-change-contact-code'>, options?: CallOptions) => invoke<RequestOf<'profile.send-change-contact-code'>, ResponseOf<'profile.send-change-contact-code'>>('profile.send-change-contact-code', routes['profile.send-change-contact-code'], request, options),
  sendTwoFactorCode: (request: RequestOf<'profile.send-two-factor-code'>, options?: CallOptions) => invoke<RequestOf<'profile.send-two-factor-code'>, ResponseOf<'profile.send-two-factor-code'>>('profile.send-two-factor-code', routes['profile.send-two-factor-code'], request, options),
  sendVerificationCode: (request: RequestOf<'profile.send-verification-code'>, options?: CallOptions) => invoke<RequestOf<'profile.send-verification-code'>, ResponseOf<'profile.send-verification-code'>>('profile.send-verification-code', routes['profile.send-verification-code'], request, options),
  sessions: (request: RequestOf<'profile.sessions'>, options?: CallOptions) => invoke<RequestOf<'profile.sessions'>, ResponseOf<'profile.sessions'>>('profile.sessions', routes['profile.sessions'], request, options),
  setupTotp: (request: RequestOf<'profile.setup-totp'>, options?: CallOptions) => invoke<RequestOf<'profile.setup-totp'>, ResponseOf<'profile.setup-totp'>>('profile.setup-totp', routes['profile.setup-totp'], request, options),
  unlinkExternal: (request: RequestOf<'profile.unlink-external'>, options?: CallOptions) => invoke<RequestOf<'profile.unlink-external'>, ResponseOf<'profile.unlink-external'>>('profile.unlink-external', routes['profile.unlink-external'], request, options),
  update: (request: RequestOf<'profile.update'>, options?: CallOptions) => invoke<RequestOf<'profile.update'>, ResponseOf<'profile.update'>>('profile.update', routes['profile.update'], request, options),
  updateLoginIpAllowList: (request: RequestOf<'profile.update-login-ip-allow-list'>, options?: CallOptions) => invoke<RequestOf<'profile.update-login-ip-allow-list'>, ResponseOf<'profile.update-login-ip-allow-list'>>('profile.update-login-ip-allow-list', routes['profile.update-login-ip-allow-list'], request, options),
  updateNotificationPreference: (request: RequestOf<'profile.update-notification-preference'>, options?: CallOptions) => invoke<RequestOf<'profile.update-notification-preference'>, ResponseOf<'profile.update-notification-preference'>>('profile.update-notification-preference', routes['profile.update-notification-preference'], request, options),
  verifyContact: (request: RequestOf<'profile.verify-contact'>, options?: CallOptions) => invoke<RequestOf<'profile.verify-contact'>, ResponseOf<'profile.verify-contact'>>('profile.verify-contact', routes['profile.verify-contact'], request, options),
}

/** 资源 `report-dataset-rows` 的操作 */
export const reportDatasetRows = {
  list: (request: RequestOf<'report-dataset-rows.list'>, options?: CallOptions) => invoke<RequestOf<'report-dataset-rows.list'>, ResponseOf<'report-dataset-rows.list'>>('report-dataset-rows.list', routes['report-dataset-rows.list'], request, options),
}

/** 资源 `report-datasets` 的操作 */
export const reportDatasets = {
  list: (request: RequestOf<'report-datasets.list'>, options?: CallOptions) => invoke<RequestOf<'report-datasets.list'>, ResponseOf<'report-datasets.list'>>('report-datasets.list', routes['report-datasets.list'], request, options),
  query: (request: RequestOf<'report-datasets.query'>, options?: CallOptions) => invoke<RequestOf<'report-datasets.query'>, ResponseOf<'report-datasets.query'>>('report-datasets.query', routes['report-datasets.query'], request, options),
}

/** 资源 `reports` 的操作 */
export const reports = {
  browse: (request: RequestOf<'reports.browse'>, options?: CallOptions) => invoke<RequestOf<'reports.browse'>, ResponseOf<'reports.browse'>>('reports.browse', routes['reports.browse'], request, options),
  create: (request: RequestOf<'reports.create'>, options?: CallOptions) => invoke<RequestOf<'reports.create'>, ResponseOf<'reports.create'>>('reports.create', routes['reports.create'], request, options),
  delete: (request: RequestOf<'reports.delete'>, options?: CallOptions) => invoke<RequestOf<'reports.delete'>, ResponseOf<'reports.delete'>>('reports.delete', routes['reports.delete'], request, options),
  get: (request: RequestOf<'reports.get'>, options?: CallOptions) => invoke<RequestOf<'reports.get'>, ResponseOf<'reports.get'>>('reports.get', routes['reports.get'], request, options),
  list: (request: RequestOf<'reports.list'>, options?: CallOptions) => invoke<RequestOf<'reports.list'>, ResponseOf<'reports.list'>>('reports.list', routes['reports.list'], request, options),
  listVersions: (request: RequestOf<'reports.list-versions'>, options?: CallOptions) => invoke<RequestOf<'reports.list-versions'>, ResponseOf<'reports.list-versions'>>('reports.list-versions', routes['reports.list-versions'], request, options),
  publish: (request: RequestOf<'reports.publish'>, options?: CallOptions) => invoke<RequestOf<'reports.publish'>, ResponseOf<'reports.publish'>>('reports.publish', routes['reports.publish'], request, options),
  resolve: (request: RequestOf<'reports.resolve'>, options?: CallOptions) => invoke<RequestOf<'reports.resolve'>, ResponseOf<'reports.resolve'>>('reports.resolve', routes['reports.resolve'], request, options),
  restoreVersion: (request: RequestOf<'reports.restore-version'>, options?: CallOptions) => invoke<RequestOf<'reports.restore-version'>, ResponseOf<'reports.restore-version'>>('reports.restore-version', routes['reports.restore-version'], request, options),
  setStatus: (request: RequestOf<'reports.set-status'>, options?: CallOptions) => invoke<RequestOf<'reports.set-status'>, ResponseOf<'reports.set-status'>>('reports.set-status', routes['reports.set-status'], request, options),
  update: (request: RequestOf<'reports.update'>, options?: CallOptions) => invoke<RequestOf<'reports.update'>, ResponseOf<'reports.update'>>('reports.update', routes['reports.update'], request, options),
}

/** 资源 `roles` 的操作 */
export const roles = {
  assign: (request: RequestOf<'roles.assign'>, options?: CallOptions) => invoke<RequestOf<'roles.assign'>, ResponseOf<'roles.assign'>>('roles.assign', routes['roles.assign'], request, options),
  byUser: (request: RequestOf<'roles.by-user'>, options?: CallOptions) => invoke<RequestOf<'roles.by-user'>, ResponseOf<'roles.by-user'>>('roles.by-user', routes['roles.by-user'], request, options),
  create: (request: RequestOf<'roles.create'>, options?: CallOptions) => invoke<RequestOf<'roles.create'>, ResponseOf<'roles.create'>>('roles.create', routes['roles.create'], request, options),
  delete: (request: RequestOf<'roles.delete'>, options?: CallOptions) => invoke<RequestOf<'roles.delete'>, ResponseOf<'roles.delete'>>('roles.delete', routes['roles.delete'], request, options),
  deny: (request: RequestOf<'roles.deny'>, options?: CallOptions) => invoke<RequestOf<'roles.deny'>, ResponseOf<'roles.deny'>>('roles.deny', routes['roles.deny'], request, options),
  get: (request: RequestOf<'roles.get'>, options?: CallOptions) => invoke<RequestOf<'roles.get'>, ResponseOf<'roles.get'>>('roles.get', routes['roles.get'], request, options),
  grant: (request: RequestOf<'roles.grant'>, options?: CallOptions) => invoke<RequestOf<'roles.grant'>, ResponseOf<'roles.grant'>>('roles.grant', routes['roles.grant'], request, options),
  hierarchy: (request: RequestOf<'roles.hierarchy'>, options?: CallOptions) => invoke<RequestOf<'roles.hierarchy'>, ResponseOf<'roles.hierarchy'>>('roles.hierarchy', routes['roles.hierarchy'], request, options),
  list: (request: RequestOf<'roles.list'>, options?: CallOptions) => invoke<RequestOf<'roles.list'>, ResponseOf<'roles.list'>>('roles.list', routes['roles.list'], request, options),
  members: (request: RequestOf<'roles.members'>, options?: CallOptions) => invoke<RequestOf<'roles.members'>, ResponseOf<'roles.members'>>('roles.members', routes['roles.members'], request, options),
  revoke: (request: RequestOf<'roles.revoke'>, options?: CallOptions) => invoke<RequestOf<'roles.revoke'>, ResponseOf<'roles.revoke'>>('roles.revoke', routes['roles.revoke'], request, options),
  setParents: (request: RequestOf<'roles.set-parents'>, options?: CallOptions) => invoke<RequestOf<'roles.set-parents'>, ResponseOf<'roles.set-parents'>>('roles.set-parents', routes['roles.set-parents'], request, options),
  unassign: (request: RequestOf<'roles.unassign'>, options?: CallOptions) => invoke<RequestOf<'roles.unassign'>, ResponseOf<'roles.unassign'>>('roles.unassign', routes['roles.unassign'], request, options),
  update: (request: RequestOf<'roles.update'>, options?: CallOptions) => invoke<RequestOf<'roles.update'>, ResponseOf<'roles.update'>>('roles.update', routes['roles.update'], request, options),
  updateMember: (request: RequestOf<'roles.update-member'>, options?: CallOptions) => invoke<RequestOf<'roles.update-member'>, ResponseOf<'roles.update-member'>>('roles.update-member', routes['roles.update-member'], request, options),
}

/** 资源 `server` 的操作 */
export const server = {
  get: (request: RequestOf<'server.get'>, options?: CallOptions) => invoke<RequestOf<'server.get'>, ResponseOf<'server.get'>>('server.get', routes['server.get'], request, options),
  packages: (request: RequestOf<'server.packages'>, options?: CallOptions) => invoke<RequestOf<'server.packages'>, ResponseOf<'server.packages'>>('server.packages', routes['server.packages'], request, options),
}

/** 资源 `session-roles` 的操作 */
export const sessionRoles = {
  get: (request: RequestOf<'session-roles.get'>, options?: CallOptions) => invoke<RequestOf<'session-roles.get'>, ResponseOf<'session-roles.get'>>('session-roles.get', routes['session-roles.get'], request, options),
  list: (request: RequestOf<'session-roles.list'>, options?: CallOptions) => invoke<RequestOf<'session-roles.list'>, ResponseOf<'session-roles.list'>>('session-roles.list', routes['session-roles.list'], request, options),
}

/** 资源 `sessions` 的操作 */
export const sessions = {
  list: (request: RequestOf<'sessions.list'>, options?: CallOptions) => invoke<RequestOf<'sessions.list'>, ResponseOf<'sessions.list'>>('sessions.list', routes['sessions.list'], request, options),
  revoke: (request: RequestOf<'sessions.revoke'>, options?: CallOptions) => invoke<RequestOf<'sessions.revoke'>, ResponseOf<'sessions.revoke'>>('sessions.revoke', routes['sessions.revoke'], request, options),
  summary: (request: RequestOf<'sessions.summary'>, options?: CallOptions) => invoke<RequestOf<'sessions.summary'>, ResponseOf<'sessions.summary'>>('sessions.summary', routes['sessions.summary'], request, options),
}

/** 资源 `site` 的操作 */
export const site = {
  get: (request: RequestOf<'site.get'>, options?: CallOptions) => invoke<RequestOf<'site.get'>, ResponseOf<'site.get'>>('site.get', routes['site.get'], request, options),
  resolve: (request: RequestOf<'site.resolve'>, options?: CallOptions) => invoke<RequestOf<'site.resolve'>, ResponseOf<'site.resolve'>>('site.resolve', routes['site.resolve'], request, options),
  update: (request: RequestOf<'site.update'>, options?: CallOptions) => invoke<RequestOf<'site.update'>, ResponseOf<'site.update'>>('site.update', routes['site.update'], request, options),
}

/** 资源 `sms-configs` 的操作 */
export const smsConfigs = {
  create: (request: RequestOf<'sms-configs.create'>, options?: CallOptions) => invoke<RequestOf<'sms-configs.create'>, ResponseOf<'sms-configs.create'>>('sms-configs.create', routes['sms-configs.create'], request, options),
  delete: (request: RequestOf<'sms-configs.delete'>, options?: CallOptions) => invoke<RequestOf<'sms-configs.delete'>, ResponseOf<'sms-configs.delete'>>('sms-configs.delete', routes['sms-configs.delete'], request, options),
  get: (request: RequestOf<'sms-configs.get'>, options?: CallOptions) => invoke<RequestOf<'sms-configs.get'>, ResponseOf<'sms-configs.get'>>('sms-configs.get', routes['sms-configs.get'], request, options),
  list: (request: RequestOf<'sms-configs.list'>, options?: CallOptions) => invoke<RequestOf<'sms-configs.list'>, ResponseOf<'sms-configs.list'>>('sms-configs.list', routes['sms-configs.list'], request, options),
  setDefault: (request: RequestOf<'sms-configs.set-default'>, options?: CallOptions) => invoke<RequestOf<'sms-configs.set-default'>, ResponseOf<'sms-configs.set-default'>>('sms-configs.set-default', routes['sms-configs.set-default'], request, options),
  update: (request: RequestOf<'sms-configs.update'>, options?: CallOptions) => invoke<RequestOf<'sms-configs.update'>, ResponseOf<'sms-configs.update'>>('sms-configs.update', routes['sms-configs.update'], request, options),
}

/** 资源 `sms` 的操作 */
export const sms = {
  cancel: (request: RequestOf<'sms.cancel'>, options?: CallOptions) => invoke<RequestOf<'sms.cancel'>, ResponseOf<'sms.cancel'>>('sms.cancel', routes['sms.cancel'], request, options),
  delete: (request: RequestOf<'sms.delete'>, options?: CallOptions) => invoke<RequestOf<'sms.delete'>, ResponseOf<'sms.delete'>>('sms.delete', routes['sms.delete'], request, options),
  get: (request: RequestOf<'sms.get'>, options?: CallOptions) => invoke<RequestOf<'sms.get'>, ResponseOf<'sms.get'>>('sms.get', routes['sms.get'], request, options),
  list: (request: RequestOf<'sms.list'>, options?: CallOptions) => invoke<RequestOf<'sms.list'>, ResponseOf<'sms.list'>>('sms.list', routes['sms.list'], request, options),
  resend: (request: RequestOf<'sms.resend'>, options?: CallOptions) => invoke<RequestOf<'sms.resend'>, ResponseOf<'sms.resend'>>('sms.resend', routes['sms.resend'], request, options),
}

/** 资源 `step-up-rules` 的操作 */
export const stepUpRules = {
  create: (request: RequestOf<'step-up-rules.create'>, options?: CallOptions) => invoke<RequestOf<'step-up-rules.create'>, ResponseOf<'step-up-rules.create'>>('step-up-rules.create', routes['step-up-rules.create'], request, options),
  delete: (request: RequestOf<'step-up-rules.delete'>, options?: CallOptions) => invoke<RequestOf<'step-up-rules.delete'>, ResponseOf<'step-up-rules.delete'>>('step-up-rules.delete', routes['step-up-rules.delete'], request, options),
  list: (request: RequestOf<'step-up-rules.list'>, options?: CallOptions) => invoke<RequestOf<'step-up-rules.list'>, ResponseOf<'step-up-rules.list'>>('step-up-rules.list', routes['step-up-rules.list'], request, options),
  operations: (request: RequestOf<'step-up-rules.operations'>, options?: CallOptions) => invoke<RequestOf<'step-up-rules.operations'>, ResponseOf<'step-up-rules.operations'>>('step-up-rules.operations', routes['step-up-rules.operations'], request, options),
  update: (request: RequestOf<'step-up-rules.update'>, options?: CallOptions) => invoke<RequestOf<'step-up-rules.update'>, ResponseOf<'step-up-rules.update'>>('step-up-rules.update', routes['step-up-rules.update'], request, options),
}

/** 资源 `storage-configs` 的操作 */
export const storageConfigs = {
  create: (request: RequestOf<'storage-configs.create'>, options?: CallOptions) => invoke<RequestOf<'storage-configs.create'>, ResponseOf<'storage-configs.create'>>('storage-configs.create', routes['storage-configs.create'], request, options),
  delete: (request: RequestOf<'storage-configs.delete'>, options?: CallOptions) => invoke<RequestOf<'storage-configs.delete'>, ResponseOf<'storage-configs.delete'>>('storage-configs.delete', routes['storage-configs.delete'], request, options),
  get: (request: RequestOf<'storage-configs.get'>, options?: CallOptions) => invoke<RequestOf<'storage-configs.get'>, ResponseOf<'storage-configs.get'>>('storage-configs.get', routes['storage-configs.get'], request, options),
  list: (request: RequestOf<'storage-configs.list'>, options?: CallOptions) => invoke<RequestOf<'storage-configs.list'>, ResponseOf<'storage-configs.list'>>('storage-configs.list', routes['storage-configs.list'], request, options),
  setDefault: (request: RequestOf<'storage-configs.set-default'>, options?: CallOptions) => invoke<RequestOf<'storage-configs.set-default'>, ResponseOf<'storage-configs.set-default'>>('storage-configs.set-default', routes['storage-configs.set-default'], request, options),
  setStatus: (request: RequestOf<'storage-configs.set-status'>, options?: CallOptions) => invoke<RequestOf<'storage-configs.set-status'>, ResponseOf<'storage-configs.set-status'>>('storage-configs.set-status', routes['storage-configs.set-status'], request, options),
  update: (request: RequestOf<'storage-configs.update'>, options?: CallOptions) => invoke<RequestOf<'storage-configs.update'>, ResponseOf<'storage-configs.update'>>('storage-configs.update', routes['storage-configs.update'], request, options),
}

/** 资源 `sub-accounts` 的操作 */
export const subAccounts = {
  create: (request: RequestOf<'sub-accounts.create'>, options?: CallOptions) => invoke<RequestOf<'sub-accounts.create'>, ResponseOf<'sub-accounts.create'>>('sub-accounts.create', routes['sub-accounts.create'], request, options),
  get: (request: RequestOf<'sub-accounts.get'>, options?: CallOptions) => invoke<RequestOf<'sub-accounts.get'>, ResponseOf<'sub-accounts.get'>>('sub-accounts.get', routes['sub-accounts.get'], request, options),
  grantablePermissions: (request: RequestOf<'sub-accounts.grantable-permissions'>, options?: CallOptions) => invoke<RequestOf<'sub-accounts.grantable-permissions'>, ResponseOf<'sub-accounts.grantable-permissions'>>('sub-accounts.grantable-permissions', routes['sub-accounts.grantable-permissions'], request, options),
  list: (request: RequestOf<'sub-accounts.list'>, options?: CallOptions) => invoke<RequestOf<'sub-accounts.list'>, ResponseOf<'sub-accounts.list'>>('sub-accounts.list', routes['sub-accounts.list'], request, options),
  resetPassword: (request: RequestOf<'sub-accounts.reset-password'>, options?: CallOptions) => invoke<RequestOf<'sub-accounts.reset-password'>, ResponseOf<'sub-accounts.reset-password'>>('sub-accounts.reset-password', routes['sub-accounts.reset-password'], request, options),
  resetTwoFactor: (request: RequestOf<'sub-accounts.reset-two-factor'>, options?: CallOptions) => invoke<RequestOf<'sub-accounts.reset-two-factor'>, ResponseOf<'sub-accounts.reset-two-factor'>>('sub-accounts.reset-two-factor', routes['sub-accounts.reset-two-factor'], request, options),
  setStatus: (request: RequestOf<'sub-accounts.set-status'>, options?: CallOptions) => invoke<RequestOf<'sub-accounts.set-status'>, ResponseOf<'sub-accounts.set-status'>>('sub-accounts.set-status', routes['sub-accounts.set-status'], request, options),
  update: (request: RequestOf<'sub-accounts.update'>, options?: CallOptions) => invoke<RequestOf<'sub-accounts.update'>, ResponseOf<'sub-accounts.update'>>('sub-accounts.update', routes['sub-accounts.update'], request, options),
}

/** 资源 `subscription` 的操作 */
export const subscription = {
  get: (request: RequestOf<'subscription.get'>, options?: CallOptions) => invoke<RequestOf<'subscription.get'>, ResponseOf<'subscription.get'>>('subscription.get', routes['subscription.get'], request, options),
}

/** 资源 `tasks` 的操作 */
export const tasks = {
  addAssignees: (request: RequestOf<'tasks.add-assignees'>, options?: CallOptions) => invoke<RequestOf<'tasks.add-assignees'>, ResponseOf<'tasks.add-assignees'>>('tasks.add-assignees', routes['tasks.add-assignees'], request, options),
  approve: (request: RequestOf<'tasks.approve'>, options?: CallOptions) => invoke<RequestOf<'tasks.approve'>, ResponseOf<'tasks.approve'>>('tasks.approve', routes['tasks.approve'], request, options),
  complete: (request: RequestOf<'tasks.complete'>, options?: CallOptions) => invoke<RequestOf<'tasks.complete'>, ResponseOf<'tasks.complete'>>('tasks.complete', routes['tasks.complete'], request, options),
  list: (request: RequestOf<'tasks.list'>, options?: CallOptions) => invoke<RequestOf<'tasks.list'>, ResponseOf<'tasks.list'>>('tasks.list', routes['tasks.list'], request, options),
  removeAssignees: (request: RequestOf<'tasks.remove-assignees'>, options?: CallOptions) => invoke<RequestOf<'tasks.remove-assignees'>, ResponseOf<'tasks.remove-assignees'>>('tasks.remove-assignees', routes['tasks.remove-assignees'], request, options),
  resubmit: (request: RequestOf<'tasks.resubmit'>, options?: CallOptions) => invoke<RequestOf<'tasks.resubmit'>, ResponseOf<'tasks.resubmit'>>('tasks.resubmit', routes['tasks.resubmit'], request, options),
  return: (request: RequestOf<'tasks.return'>, options?: CallOptions) => invoke<RequestOf<'tasks.return'>, ResponseOf<'tasks.return'>>('tasks.return', routes['tasks.return'], request, options),
  transfer: (request: RequestOf<'tasks.transfer'>, options?: CallOptions) => invoke<RequestOf<'tasks.transfer'>, ResponseOf<'tasks.transfer'>>('tasks.transfer', routes['tasks.transfer'], request, options),
}

/** 资源 `telegram-bots` 的操作 */
export const telegramBots = {
  create: (request: RequestOf<'telegram-bots.create'>, options?: CallOptions) => invoke<RequestOf<'telegram-bots.create'>, ResponseOf<'telegram-bots.create'>>('telegram-bots.create', routes['telegram-bots.create'], request, options),
  delete: (request: RequestOf<'telegram-bots.delete'>, options?: CallOptions) => invoke<RequestOf<'telegram-bots.delete'>, ResponseOf<'telegram-bots.delete'>>('telegram-bots.delete', routes['telegram-bots.delete'], request, options),
  get: (request: RequestOf<'telegram-bots.get'>, options?: CallOptions) => invoke<RequestOf<'telegram-bots.get'>, ResponseOf<'telegram-bots.get'>>('telegram-bots.get', routes['telegram-bots.get'], request, options),
  list: (request: RequestOf<'telegram-bots.list'>, options?: CallOptions) => invoke<RequestOf<'telegram-bots.list'>, ResponseOf<'telegram-bots.list'>>('telegram-bots.list', routes['telegram-bots.list'], request, options),
  options: (request: RequestOf<'telegram-bots.options'>, options?: CallOptions) => invoke<RequestOf<'telegram-bots.options'>, ResponseOf<'telegram-bots.options'>>('telegram-bots.options', routes['telegram-bots.options'], request, options),
  update: (request: RequestOf<'telegram-bots.update'>, options?: CallOptions) => invoke<RequestOf<'telegram-bots.update'>, ResponseOf<'telegram-bots.update'>>('telegram-bots.update', routes['telegram-bots.update'], request, options),
}

/** 资源 `telegram-chat-bindings` 的操作 */
export const telegramChatBindings = {
  confirm: (request: RequestOf<'telegram-chat-bindings.confirm'>, options?: CallOptions) => invoke<RequestOf<'telegram-chat-bindings.confirm'>, ResponseOf<'telegram-chat-bindings.confirm'>>('telegram-chat-bindings.confirm', routes['telegram-chat-bindings.confirm'], request, options),
  create: (request: RequestOf<'telegram-chat-bindings.create'>, options?: CallOptions) => invoke<RequestOf<'telegram-chat-bindings.create'>, ResponseOf<'telegram-chat-bindings.create'>>('telegram-chat-bindings.create', routes['telegram-chat-bindings.create'], request, options),
  delete: (request: RequestOf<'telegram-chat-bindings.delete'>, options?: CallOptions) => invoke<RequestOf<'telegram-chat-bindings.delete'>, ResponseOf<'telegram-chat-bindings.delete'>>('telegram-chat-bindings.delete', routes['telegram-chat-bindings.delete'], request, options),
  list: (request: RequestOf<'telegram-chat-bindings.list'>, options?: CallOptions) => invoke<RequestOf<'telegram-chat-bindings.list'>, ResponseOf<'telegram-chat-bindings.list'>>('telegram-chat-bindings.list', routes['telegram-chat-bindings.list'], request, options),
  options: (request: RequestOf<'telegram-chat-bindings.options'>, options?: CallOptions) => invoke<RequestOf<'telegram-chat-bindings.options'>, ResponseOf<'telegram-chat-bindings.options'>>('telegram-chat-bindings.options', routes['telegram-chat-bindings.options'], request, options),
  owners: (request: RequestOf<'telegram-chat-bindings.owners'>, options?: CallOptions) => invoke<RequestOf<'telegram-chat-bindings.owners'>, ResponseOf<'telegram-chat-bindings.owners'>>('telegram-chat-bindings.owners', routes['telegram-chat-bindings.owners'], request, options),
}

/** 资源 `telegram-relay-rules` 的操作 */
export const telegramRelayRules = {
  create: (request: RequestOf<'telegram-relay-rules.create'>, options?: CallOptions) => invoke<RequestOf<'telegram-relay-rules.create'>, ResponseOf<'telegram-relay-rules.create'>>('telegram-relay-rules.create', routes['telegram-relay-rules.create'], request, options),
  delete: (request: RequestOf<'telegram-relay-rules.delete'>, options?: CallOptions) => invoke<RequestOf<'telegram-relay-rules.delete'>, ResponseOf<'telegram-relay-rules.delete'>>('telegram-relay-rules.delete', routes['telegram-relay-rules.delete'], request, options),
  get: (request: RequestOf<'telegram-relay-rules.get'>, options?: CallOptions) => invoke<RequestOf<'telegram-relay-rules.get'>, ResponseOf<'telegram-relay-rules.get'>>('telegram-relay-rules.get', routes['telegram-relay-rules.get'], request, options),
  list: (request: RequestOf<'telegram-relay-rules.list'>, options?: CallOptions) => invoke<RequestOf<'telegram-relay-rules.list'>, ResponseOf<'telegram-relay-rules.list'>>('telegram-relay-rules.list', routes['telegram-relay-rules.list'], request, options),
  options: (request: RequestOf<'telegram-relay-rules.options'>, options?: CallOptions) => invoke<RequestOf<'telegram-relay-rules.options'>, ResponseOf<'telegram-relay-rules.options'>>('telegram-relay-rules.options', routes['telegram-relay-rules.options'], request, options),
  update: (request: RequestOf<'telegram-relay-rules.update'>, options?: CallOptions) => invoke<RequestOf<'telegram-relay-rules.update'>, ResponseOf<'telegram-relay-rules.update'>>('telegram-relay-rules.update', routes['telegram-relay-rules.update'], request, options),
}

/** 资源 `tenant-members` 的操作 */
export const tenantMembers = {
  create: (request: RequestOf<'tenant-members.create'>, options?: CallOptions) => invoke<RequestOf<'tenant-members.create'>, ResponseOf<'tenant-members.create'>>('tenant-members.create', routes['tenant-members.create'], request, options),
  delete: (request: RequestOf<'tenant-members.delete'>, options?: CallOptions) => invoke<RequestOf<'tenant-members.delete'>, ResponseOf<'tenant-members.delete'>>('tenant-members.delete', routes['tenant-members.delete'], request, options),
  list: (request: RequestOf<'tenant-members.list'>, options?: CallOptions) => invoke<RequestOf<'tenant-members.list'>, ResponseOf<'tenant-members.list'>>('tenant-members.list', routes['tenant-members.list'], request, options),
}

/** 资源 `tenants` 的操作 */
export const tenants = {
  changeEdition: (request: RequestOf<'tenants.change-edition'>, options?: CallOptions) => invoke<RequestOf<'tenants.change-edition'>, ResponseOf<'tenants.change-edition'>>('tenants.change-edition', routes['tenants.change-edition'], request, options),
  configureDatabase: (request: RequestOf<'tenants.configure-database'>, options?: CallOptions) => invoke<RequestOf<'tenants.configure-database'>, ResponseOf<'tenants.configure-database'>>('tenants.configure-database', routes['tenants.configure-database'], request, options),
  create: (request: RequestOf<'tenants.create'>, options?: CallOptions) => invoke<RequestOf<'tenants.create'>, ResponseOf<'tenants.create'>>('tenants.create', routes['tenants.create'], request, options),
  delete: (request: RequestOf<'tenants.delete'>, options?: CallOptions) => invoke<RequestOf<'tenants.delete'>, ResponseOf<'tenants.delete'>>('tenants.delete', routes['tenants.delete'], request, options),
  get: (request: RequestOf<'tenants.get'>, options?: CallOptions) => invoke<RequestOf<'tenants.get'>, ResponseOf<'tenants.get'>>('tenants.get', routes['tenants.get'], request, options),
  initializeAdmin: (request: RequestOf<'tenants.initialize-admin'>, options?: CallOptions) => invoke<RequestOf<'tenants.initialize-admin'>, ResponseOf<'tenants.initialize-admin'>>('tenants.initialize-admin', routes['tenants.initialize-admin'], request, options),
  initializeDatabase: (request: RequestOf<'tenants.initialize-database'>, options?: CallOptions) => invoke<RequestOf<'tenants.initialize-database'>, ResponseOf<'tenants.initialize-database'>>('tenants.initialize-database', routes['tenants.initialize-database'], request, options),
  list: (request: RequestOf<'tenants.list'>, options?: CallOptions) => invoke<RequestOf<'tenants.list'>, ResponseOf<'tenants.list'>>('tenants.list', routes['tenants.list'], request, options),
  mine: (request: RequestOf<'tenants.mine'>, options?: CallOptions) => invoke<RequestOf<'tenants.mine'>, ResponseOf<'tenants.mine'>>('tenants.mine', routes['tenants.mine'], request, options),
  quotas: (request: RequestOf<'tenants.quotas'>, options?: CallOptions) => invoke<RequestOf<'tenants.quotas'>, ResponseOf<'tenants.quotas'>>('tenants.quotas', routes['tenants.quotas'], request, options),
  resume: (request: RequestOf<'tenants.resume'>, options?: CallOptions) => invoke<RequestOf<'tenants.resume'>, ResponseOf<'tenants.resume'>>('tenants.resume', routes['tenants.resume'], request, options),
  suspend: (request: RequestOf<'tenants.suspend'>, options?: CallOptions) => invoke<RequestOf<'tenants.suspend'>, ResponseOf<'tenants.suspend'>>('tenants.suspend', routes['tenants.suspend'], request, options),
  transferOwner: (request: RequestOf<'tenants.transfer-owner'>, options?: CallOptions) => invoke<RequestOf<'tenants.transfer-owner'>, ResponseOf<'tenants.transfer-owner'>>('tenants.transfer-owner', routes['tenants.transfer-owner'], request, options),
  update: (request: RequestOf<'tenants.update'>, options?: CallOptions) => invoke<RequestOf<'tenants.update'>, ResponseOf<'tenants.update'>>('tenants.update', routes['tenants.update'], request, options),
}

/** 资源 `traces` 的操作 */
export const traces = {
  timeline: (request: RequestOf<'traces.timeline'>, options?: CallOptions) => invoke<RequestOf<'traces.timeline'>, ResponseOf<'traces.timeline'>>('traces.timeline', routes['traces.timeline'], request, options),
}

/** 资源 `user-data-scopes` 的操作 */
export const userDataScopes = {
  get: (request: RequestOf<'user-data-scopes.get'>, options?: CallOptions) => invoke<RequestOf<'user-data-scopes.get'>, ResponseOf<'user-data-scopes.get'>>('user-data-scopes.get', routes['user-data-scopes.get'], request, options),
  set: (request: RequestOf<'user-data-scopes.set'>, options?: CallOptions) => invoke<RequestOf<'user-data-scopes.set'>, ResponseOf<'user-data-scopes.set'>>('user-data-scopes.set', routes['user-data-scopes.set'], request, options),
}

/** 资源 `user-grants` 的操作 */
export const userGrants = {
  deny: (request: RequestOf<'user-grants.deny'>, options?: CallOptions) => invoke<RequestOf<'user-grants.deny'>, ResponseOf<'user-grants.deny'>>('user-grants.deny', routes['user-grants.deny'], request, options),
  grant: (request: RequestOf<'user-grants.grant'>, options?: CallOptions) => invoke<RequestOf<'user-grants.grant'>, ResponseOf<'user-grants.grant'>>('user-grants.grant', routes['user-grants.grant'], request, options),
  list: (request: RequestOf<'user-grants.list'>, options?: CallOptions) => invoke<RequestOf<'user-grants.list'>, ResponseOf<'user-grants.list'>>('user-grants.list', routes['user-grants.list'], request, options),
  revoke: (request: RequestOf<'user-grants.revoke'>, options?: CallOptions) => invoke<RequestOf<'user-grants.revoke'>, ResponseOf<'user-grants.revoke'>>('user-grants.revoke', routes['user-grants.revoke'], request, options),
}

/** 资源 `user-settings` 的操作 */
export const userSettings = {
  get: (request: RequestOf<'user-settings.get'>, options?: CallOptions) => invoke<RequestOf<'user-settings.get'>, ResponseOf<'user-settings.get'>>('user-settings.get', routes['user-settings.get'], request, options),
  update: (request: RequestOf<'user-settings.update'>, options?: CallOptions) => invoke<RequestOf<'user-settings.update'>, ResponseOf<'user-settings.update'>>('user-settings.update', routes['user-settings.update'], request, options),
}

/** 资源 `users` 的操作 */
export const users = {
  create: (request: RequestOf<'users.create'>, options?: CallOptions) => invoke<RequestOf<'users.create'>, ResponseOf<'users.create'>>('users.create', routes['users.create'], request, options),
  delete: (request: RequestOf<'users.delete'>, options?: CallOptions) => invoke<RequestOf<'users.delete'>, ResponseOf<'users.delete'>>('users.delete', routes['users.delete'], request, options),
  detail: (request: RequestOf<'users.detail'>, options?: CallOptions) => invoke<RequestOf<'users.detail'>, ResponseOf<'users.detail'>>('users.detail', routes['users.detail'], request, options),
  disable: (request: RequestOf<'users.disable'>, options?: CallOptions) => invoke<RequestOf<'users.disable'>, ResponseOf<'users.disable'>>('users.disable', routes['users.disable'], request, options),
  enable: (request: RequestOf<'users.enable'>, options?: CallOptions) => invoke<RequestOf<'users.enable'>, ResponseOf<'users.enable'>>('users.enable', routes['users.enable'], request, options),
  get: (request: RequestOf<'users.get'>, options?: CallOptions) => invoke<RequestOf<'users.get'>, ResponseOf<'users.get'>>('users.get', routes['users.get'], request, options),
  import: (request: RequestOf<'users.import'>, options?: CallOptions) => invoke<RequestOf<'users.import'>, ResponseOf<'users.import'>>('users.import', routes['users.import'], request, options),
  list: (request: RequestOf<'users.list'>, options?: CallOptions) => invoke<RequestOf<'users.list'>, ResponseOf<'users.list'>>('users.list', routes['users.list'], request, options),
  lock: (request: RequestOf<'users.lock'>, options?: CallOptions) => invoke<RequestOf<'users.lock'>, ResponseOf<'users.lock'>>('users.lock', routes['users.lock'], request, options),
  loginPolicy: (request: RequestOf<'users.login-policy'>, options?: CallOptions) => invoke<RequestOf<'users.login-policy'>, ResponseOf<'users.login-policy'>>('users.login-policy', routes['users.login-policy'], request, options),
  resetPassword: (request: RequestOf<'users.reset-password'>, options?: CallOptions) => invoke<RequestOf<'users.reset-password'>, ResponseOf<'users.reset-password'>>('users.reset-password', routes['users.reset-password'], request, options),
  resetTwoFactor: (request: RequestOf<'users.reset-two-factor'>, options?: CallOptions) => invoke<RequestOf<'users.reset-two-factor'>, ResponseOf<'users.reset-two-factor'>>('users.reset-two-factor', routes['users.reset-two-factor'], request, options),
  revokeTrustedDevices: (request: RequestOf<'users.revoke-trusted-devices'>, options?: CallOptions) => invoke<RequestOf<'users.revoke-trusted-devices'>, ResponseOf<'users.revoke-trusted-devices'>>('users.revoke-trusted-devices', routes['users.revoke-trusted-devices'], request, options),
  setLoginPolicy: (request: RequestOf<'users.set-login-policy'>, options?: CallOptions) => invoke<RequestOf<'users.set-login-policy'>, ResponseOf<'users.set-login-policy'>>('users.set-login-policy', routes['users.set-login-policy'], request, options),
  unlock: (request: RequestOf<'users.unlock'>, options?: CallOptions) => invoke<RequestOf<'users.unlock'>, ResponseOf<'users.unlock'>>('users.unlock', routes['users.unlock'], request, options),
  update: (request: RequestOf<'users.update'>, options?: CallOptions) => invoke<RequestOf<'users.update'>, ResponseOf<'users.update'>>('users.update', routes['users.update'], request, options),
}

/** 资源 `versions` 的操作 */
export const versions = {
  get: (request: RequestOf<'versions.get'>, options?: CallOptions) => invoke<RequestOf<'versions.get'>, ResponseOf<'versions.get'>>('versions.get', routes['versions.get'], request, options),
  list: (request: RequestOf<'versions.list'>, options?: CallOptions) => invoke<RequestOf<'versions.list'>, ResponseOf<'versions.list'>>('versions.list', routes['versions.list'], request, options),
  plan: (request: RequestOf<'versions.plan'>, options?: CallOptions) => invoke<RequestOf<'versions.plan'>, ResponseOf<'versions.plan'>>('versions.plan', routes['versions.plan'], request, options),
  releaseLock: (request: RequestOf<'versions.release-lock'>, options?: CallOptions) => invoke<RequestOf<'versions.release-lock'>, ResponseOf<'versions.release-lock'>>('versions.release-lock', routes['versions.release-lock'], request, options),
  upgrade: (request: RequestOf<'versions.upgrade'>, options?: CallOptions) => invoke<RequestOf<'versions.upgrade'>, ResponseOf<'versions.upgrade'>>('versions.upgrade', routes['versions.upgrade'], request, options),
}

/** 资源 `webhook-deliveries` 的操作 */
export const webhookDeliveries = {
  get: (request: RequestOf<'webhook-deliveries.get'>, options?: CallOptions) => invoke<RequestOf<'webhook-deliveries.get'>, ResponseOf<'webhook-deliveries.get'>>('webhook-deliveries.get', routes['webhook-deliveries.get'], request, options),
  list: (request: RequestOf<'webhook-deliveries.list'>, options?: CallOptions) => invoke<RequestOf<'webhook-deliveries.list'>, ResponseOf<'webhook-deliveries.list'>>('webhook-deliveries.list', routes['webhook-deliveries.list'], request, options),
  redeliver: (request: RequestOf<'webhook-deliveries.redeliver'>, options?: CallOptions) => invoke<RequestOf<'webhook-deliveries.redeliver'>, ResponseOf<'webhook-deliveries.redeliver'>>('webhook-deliveries.redeliver', routes['webhook-deliveries.redeliver'], request, options),
}

/** 资源 `webhook-subscriptions` 的操作 */
export const webhookSubscriptions = {
  create: (request: RequestOf<'webhook-subscriptions.create'>, options?: CallOptions) => invoke<RequestOf<'webhook-subscriptions.create'>, ResponseOf<'webhook-subscriptions.create'>>('webhook-subscriptions.create', routes['webhook-subscriptions.create'], request, options),
  delete: (request: RequestOf<'webhook-subscriptions.delete'>, options?: CallOptions) => invoke<RequestOf<'webhook-subscriptions.delete'>, ResponseOf<'webhook-subscriptions.delete'>>('webhook-subscriptions.delete', routes['webhook-subscriptions.delete'], request, options),
  eventTypes: (request: RequestOf<'webhook-subscriptions.event-types'>, options?: CallOptions) => invoke<RequestOf<'webhook-subscriptions.event-types'>, ResponseOf<'webhook-subscriptions.event-types'>>('webhook-subscriptions.event-types', routes['webhook-subscriptions.event-types'], request, options),
  get: (request: RequestOf<'webhook-subscriptions.get'>, options?: CallOptions) => invoke<RequestOf<'webhook-subscriptions.get'>, ResponseOf<'webhook-subscriptions.get'>>('webhook-subscriptions.get', routes['webhook-subscriptions.get'], request, options),
  list: (request: RequestOf<'webhook-subscriptions.list'>, options?: CallOptions) => invoke<RequestOf<'webhook-subscriptions.list'>, ResponseOf<'webhook-subscriptions.list'>>('webhook-subscriptions.list', routes['webhook-subscriptions.list'], request, options),
  resetSecret: (request: RequestOf<'webhook-subscriptions.reset-secret'>, options?: CallOptions) => invoke<RequestOf<'webhook-subscriptions.reset-secret'>, ResponseOf<'webhook-subscriptions.reset-secret'>>('webhook-subscriptions.reset-secret', routes['webhook-subscriptions.reset-secret'], request, options),
  setStatus: (request: RequestOf<'webhook-subscriptions.set-status'>, options?: CallOptions) => invoke<RequestOf<'webhook-subscriptions.set-status'>, ResponseOf<'webhook-subscriptions.set-status'>>('webhook-subscriptions.set-status', routes['webhook-subscriptions.set-status'], request, options),
  update: (request: RequestOf<'webhook-subscriptions.update'>, options?: CallOptions) => invoke<RequestOf<'webhook-subscriptions.update'>, ResponseOf<'webhook-subscriptions.update'>>('webhook-subscriptions.update', routes['webhook-subscriptions.update'], request, options),
}

/** 资源 `workbench` 的操作 */
export const workbench = {
  widgetData: (request: RequestOf<'workbench.widget-data'>, options?: CallOptions) => invoke<RequestOf<'workbench.widget-data'>, ResponseOf<'workbench.widget-data'>>('workbench.widget-data', routes['workbench.widget-data'], request, options),
  widgets: (request: RequestOf<'workbench.widgets'>, options?: CallOptions) => invoke<RequestOf<'workbench.widgets'>, ResponseOf<'workbench.widgets'>>('workbench.widgets', routes['workbench.widgets'], request, options),
}

/** 资源 `workflow-assignees` 的操作 */
export const workflowAssignees = {
  departments: (request: RequestOf<'workflow-assignees.departments'>, options?: CallOptions) => invoke<RequestOf<'workflow-assignees.departments'>, ResponseOf<'workflow-assignees.departments'>>('workflow-assignees.departments', routes['workflow-assignees.departments'], request, options),
  positions: (request: RequestOf<'workflow-assignees.positions'>, options?: CallOptions) => invoke<RequestOf<'workflow-assignees.positions'>, ResponseOf<'workflow-assignees.positions'>>('workflow-assignees.positions', routes['workflow-assignees.positions'], request, options),
  roles: (request: RequestOf<'workflow-assignees.roles'>, options?: CallOptions) => invoke<RequestOf<'workflow-assignees.roles'>, ResponseOf<'workflow-assignees.roles'>>('workflow-assignees.roles', routes['workflow-assignees.roles'], request, options),
  users: (request: RequestOf<'workflow-assignees.users'>, options?: CallOptions) => invoke<RequestOf<'workflow-assignees.users'>, ResponseOf<'workflow-assignees.users'>>('workflow-assignees.users', routes['workflow-assignees.users'], request, options),
}

/** 资源 `workflow-definitions` 的操作 */
export const workflowDefinitions = {
  activityTypes: (request: RequestOf<'workflow-definitions.activity-types'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.activity-types'>, ResponseOf<'workflow-definitions.activity-types'>>('workflow-definitions.activity-types', routes['workflow-definitions.activity-types'], request, options),
  archive: (request: RequestOf<'workflow-definitions.archive'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.archive'>, ResponseOf<'workflow-definitions.archive'>>('workflow-definitions.archive', routes['workflow-definitions.archive'], request, options),
  businessTypes: (request: RequestOf<'workflow-definitions.business-types'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.business-types'>, ResponseOf<'workflow-definitions.business-types'>>('workflow-definitions.business-types', routes['workflow-definitions.business-types'], request, options),
  copy: (request: RequestOf<'workflow-definitions.copy'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.copy'>, ResponseOf<'workflow-definitions.copy'>>('workflow-definitions.copy', routes['workflow-definitions.copy'], request, options),
  create: (request: RequestOf<'workflow-definitions.create'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.create'>, ResponseOf<'workflow-definitions.create'>>('workflow-definitions.create', routes['workflow-definitions.create'], request, options),
  delete: (request: RequestOf<'workflow-definitions.delete'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.delete'>, ResponseOf<'workflow-definitions.delete'>>('workflow-definitions.delete', routes['workflow-definitions.delete'], request, options),
  disable: (request: RequestOf<'workflow-definitions.disable'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.disable'>, ResponseOf<'workflow-definitions.disable'>>('workflow-definitions.disable', routes['workflow-definitions.disable'], request, options),
  export: (request: RequestOf<'workflow-definitions.export'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.export'>, ResponseOf<'workflow-definitions.export'>>('workflow-definitions.export', routes['workflow-definitions.export'], request, options),
  get: (request: RequestOf<'workflow-definitions.get'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.get'>, ResponseOf<'workflow-definitions.get'>>('workflow-definitions.get', routes['workflow-definitions.get'], request, options),
  import: (request: RequestOf<'workflow-definitions.import'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.import'>, ResponseOf<'workflow-definitions.import'>>('workflow-definitions.import', routes['workflow-definitions.import'], request, options),
  list: (request: RequestOf<'workflow-definitions.list'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.list'>, ResponseOf<'workflow-definitions.list'>>('workflow-definitions.list', routes['workflow-definitions.list'], request, options),
  listFormTemplates: (request: RequestOf<'workflow-definitions.list-form-templates'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.list-form-templates'>, ResponseOf<'workflow-definitions.list-form-templates'>>('workflow-definitions.list-form-templates', routes['workflow-definitions.list-form-templates'], request, options),
  newVersion: (request: RequestOf<'workflow-definitions.new-version'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.new-version'>, ResponseOf<'workflow-definitions.new-version'>>('workflow-definitions.new-version', routes['workflow-definitions.new-version'], request, options),
  publish: (request: RequestOf<'workflow-definitions.publish'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.publish'>, ResponseOf<'workflow-definitions.publish'>>('workflow-definitions.publish', routes['workflow-definitions.publish'], request, options),
  simulate: (request: RequestOf<'workflow-definitions.simulate'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.simulate'>, ResponseOf<'workflow-definitions.simulate'>>('workflow-definitions.simulate', routes['workflow-definitions.simulate'], request, options),
  update: (request: RequestOf<'workflow-definitions.update'>, options?: CallOptions) => invoke<RequestOf<'workflow-definitions.update'>, ResponseOf<'workflow-definitions.update'>>('workflow-definitions.update', routes['workflow-definitions.update'], request, options),
}

/** 资源 `workflow-instances` 的操作 */
export const workflowInstances = {
  cancel: (request: RequestOf<'workflow-instances.cancel'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.cancel'>, ResponseOf<'workflow-instances.cancel'>>('workflow-instances.cancel', routes['workflow-instances.cancel'], request, options),
  get: (request: RequestOf<'workflow-instances.get'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.get'>, ResponseOf<'workflow-instances.get'>>('workflow-instances.get', routes['workflow-instances.get'], request, options),
  jump: (request: RequestOf<'workflow-instances.jump'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.jump'>, ResponseOf<'workflow-instances.jump'>>('workflow-instances.jump', routes['workflow-instances.jump'], request, options),
  list: (request: RequestOf<'workflow-instances.list'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.list'>, ResponseOf<'workflow-instances.list'>>('workflow-instances.list', routes['workflow-instances.list'], request, options),
  reassign: (request: RequestOf<'workflow-instances.reassign'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.reassign'>, ResponseOf<'workflow-instances.reassign'>>('workflow-instances.reassign', routes['workflow-instances.reassign'], request, options),
  resume: (request: RequestOf<'workflow-instances.resume'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.resume'>, ResponseOf<'workflow-instances.resume'>>('workflow-instances.resume', routes['workflow-instances.resume'], request, options),
  retry: (request: RequestOf<'workflow-instances.retry'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.retry'>, ResponseOf<'workflow-instances.retry'>>('workflow-instances.retry', routes['workflow-instances.retry'], request, options),
  signal: (request: RequestOf<'workflow-instances.signal'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.signal'>, ResponseOf<'workflow-instances.signal'>>('workflow-instances.signal', routes['workflow-instances.signal'], request, options),
  start: (request: RequestOf<'workflow-instances.start'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.start'>, ResponseOf<'workflow-instances.start'>>('workflow-instances.start', routes['workflow-instances.start'], request, options),
  statistics: (request: RequestOf<'workflow-instances.statistics'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.statistics'>, ResponseOf<'workflow-instances.statistics'>>('workflow-instances.statistics', routes['workflow-instances.statistics'], request, options),
  suspend: (request: RequestOf<'workflow-instances.suspend'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.suspend'>, ResponseOf<'workflow-instances.suspend'>>('workflow-instances.suspend', routes['workflow-instances.suspend'], request, options),
  terminate: (request: RequestOf<'workflow-instances.terminate'>, options?: CallOptions) => invoke<RequestOf<'workflow-instances.terminate'>, ResponseOf<'workflow-instances.terminate'>>('workflow-instances.terminate', routes['workflow-instances.terminate'], request, options),
}

/** 资源 `workflow-launches` 的操作 */
export const workflowLaunches = {
  getForm: (request: RequestOf<'workflow-launches.get-form'>, options?: CallOptions) => invoke<RequestOf<'workflow-launches.get-form'>, ResponseOf<'workflow-launches.get-form'>>('workflow-launches.get-form', routes['workflow-launches.get-form'], request, options),
  list: (request: RequestOf<'workflow-launches.list'>, options?: CallOptions) => invoke<RequestOf<'workflow-launches.list'>, ResponseOf<'workflow-launches.list'>>('workflow-launches.list', routes['workflow-launches.list'], request, options),
  start: (request: RequestOf<'workflow-launches.start'>, options?: CallOptions) => invoke<RequestOf<'workflow-launches.start'>, ResponseOf<'workflow-launches.start'>>('workflow-launches.start', routes['workflow-launches.start'], request, options),
}
