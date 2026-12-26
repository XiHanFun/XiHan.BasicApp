import { existsSync } from "node:fs";
import { mkdir, writeFile } from "node:fs/promises";
import { dirname, join } from "node:path";

// 已经发布过、仓库外有链接的地址 → 现在的文章。左边只增不删，右边随文章移动更新
const redirects: Record<string, string> = {
  "/introduction": "/start/introduction",
  "/why-xihan": "/start/why",
  "/why": "/start/why",
  "/overview": "/start/concepts",
  "/dev-environment": "/start/quick-start",
  "/getting-started": "/start/quick-start",
  "/project-structure": "/start/structure",
  "/faq": "/reference/troubleshooting",
  "/features": "/start/features",
  "/preview": "/start/features",
  "/api-guide": "/reference/api",
  "/configuration": "/reference/configuration",
  "/guide/beginner": "/start/quick-start",
  "/guide/first-feature": "/tutorial/backend",
  "/guide/large-project": "/start/concepts",
  "/guide/customization": "/tutorial/your-project",
  "/ai/agents": "/engineering/ai",
  "/ai/mcp": "/engineering/ai",
  "/ai/llms": "/engineering/ai",
  "/concepts/": "/reference/glossary",
  "/concepts/access-control": "/reference/glossary",
  "/concepts/admin-console": "/reference/glossary",
  "/concepts/authentication": "/reference/glossary",
  "/concepts/cluster": "/reference/glossary",
  "/concepts/config-center": "/reference/glossary",
  "/concepts/containers": "/reference/glossary",
  "/concepts/frontend-backend-separation": "/reference/glossary",
  "/concepts/https": "/reference/glossary",
  "/concepts/multi-tenancy": "/reference/glossary",
  "/concepts/realtime": "/reference/glossary",
  "/concepts/reverse-proxy": "/reference/glossary",
  "/backend/introduction": "/start/concepts",
  "/backend/request-lifecycle": "/mastery/pipeline",
  "/backend/development": "/engineering/process",
  "/backend/package": "/basics/package",
  "/backend/entity": "/basics/entity",
  "/backend/database": "/mastery/database",
  "/backend/data-model": "/reference/data-model",
  "/backend/authentication": "/advanced/authentication",
  "/backend/permission": "/advanced/authorization",
  "/backend/data-permission": "/advanced/data-permission",
  "/backend/access-policy": "/advanced/access-policy",
  "/backend/organization": "/advanced/organization",
  "/backend/multi-tenancy": "/advanced/multi-tenancy",
  "/backend/caching": "/advanced/caching",
  "/backend/scheduling": "/advanced/scheduling",
  "/backend/messaging": "/advanced/notification",
  "/backend/realtime": "/advanced/realtime",
  "/backend/file": "/advanced/file",
  "/backend/logging": "/advanced/auditing",
  "/backend/health-observability": "/engineering/monitoring",
  "/backend/settings": "/advanced/settings",
  "/backend/open-api": "/advanced/open-platform",
  "/backend/workbench": "/mastery/workbench",
  "/backend/workflow": "/mastery/workflow",
  "/backend/forms": "/mastery/forms",
  "/backend/approval": "/mastery/approval",
  "/backend/chat": "/mastery/chat",
  "/backend/printing": "/mastery/printing",
  "/backend/reporting": "/mastery/reporting",
  "/backend/ai": "/mastery/ai",
  "/backend/plugins": "/mastery/plugins",
  "/backend/cli": "/reference/cli",
  "/backend/upgrade": "/engineering/schema",
  "/backend/code-generation": "/tutorial/code-generation",
  "/backend/contracts": "/basics/contract",
  "/frontend/introduction": "/start/structure",
  "/frontend/development": "/tutorial/frontend",
  "/frontend/routing": "/basics/page",
  "/frontend/request": "/basics/contract",
  "/frontend/schema-page": "/basics/list-page",
  "/frontend/permission": "/basics/permission",
  "/frontend/theme": "/basics/theme",
  "/frontend/i18n": "/basics/i18n",
  "/frontend/icon": "/basics/components",
  "/frontend/components": "/basics/components",
  "/frontend/dynamic-island": "/mastery/dynamic-island",
  "/frontend/welcome": "/mastery/onboarding",
  "/frontend/guide": "/mastery/onboarding",
  "/frontend/realtime": "/advanced/realtime",
  "/frontend/designers": "/mastery/designers",
  "/deployment": "/engineering/deploy",
  "/deployment/prerequisites": "/engineering/deploy",
  "/deployment/docker-compose": "/engineering/docker",
  "/deployment/linux": "/engineering/linux",
  "/deployment/windows": "/engineering/windows",
  "/deployment/nginx": "/engineering/nginx",
  "/deployment/initialization": "/engineering/deploy",
  "/deployment/cluster": "/engineering/cluster",
  "/deployment/nacos": "/engineering/nacos",
  "/deployment/turn": "/engineering/turn",
  "/deployment/monitoring": "/engineering/monitoring",
  "/deployment/logging": "/engineering/monitoring",
  "/deployment/backup": "/engineering/backup",
  "/deployment/upgrade": "/engineering/upgrade",
  "/deployment/security": "/engineering/security",
  "/deployment/demo-site": "/engineering/demo-site",
  "/deployment/troubleshooting": "/reference/troubleshooting",
};

/** 跳转页：GitHub Pages 没有服务端跳转，用 meta refresh，canonical 让搜索引擎认新地址 */
function pageOf(site: string, target: string): string {
  return `<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<title>页面已移动</title>
<link rel="canonical" href="${site}${target}">
<meta http-equiv="refresh" content="0; url=${target}">
<meta name="robots" content="noindex">
</head>
<body><p>页面已移动到 <a href="${target}">${site}${target}</a></p></body>
</html>
`;
}

/** 构建结束时为每个旧地址写一张跳转页；旧地址还有文章、或目标不存在即报错，不留死链 */
export async function writeRedirects(outDir: string, site: string): Promise<void> {
  for (const [from, target] of Object.entries(redirects)) {
    const file = join(outDir, from.endsWith("/") ? `${from}index.html` : `${from}.html`);
    if (existsSync(file)) throw new Error(`跳转的旧地址还有文章：${from}`);
    if (!existsSync(join(outDir, `${target}.html`))) throw new Error(`跳转的目标不存在：${from} → ${target}`);
    await mkdir(dirname(file), { recursive: true });
    await writeFile(file, pageOf(site, target), "utf8");
  }
}
