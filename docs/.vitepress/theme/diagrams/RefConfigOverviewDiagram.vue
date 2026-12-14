<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="宿主配置分三块：ASP.NET Core 自带的键、框架节 XiHan:*（框架各特性装配时读取）与应用节 BasicApp:*（宿主与各能力包读取）；都在启动时读一次，改了要重启，只有 Logging 的日志级别随配置重载" :min-width="720">
    <div class="ref-cfg">
      <div class="xd-group">
        <div class="xd-group-title">XiHan:* 框架节 · 框架各特性在装配时按清单读取，值不合法即启动失败</div>
        <div class="xd-col">
          <div class="xd-node">
            <strong>内核与宿主</strong>
            <span class="xd-tag">Kernel</span><span class="xd-tag">Hosting</span><span class="xd-tag">Bindings</span><span class="xd-tag">Configuration</span>
            <small>特性启停与韧性、节点角色；绑定解析器读 db / cache / queue；配了 Nacos 才接入配置中心</small>
          </div>
          <div class="xd-node">
            <strong>数据与消息</strong>
            <span class="xd-tag">Persistence</span><span class="xd-tag">Caching</span><span class="xd-tag">Messaging</span><span class="xd-tag">ObjectStorage</span>
            <small>SqlSugar 与从库探测、内存 / Redis 缓存与限流、发件箱与消息代理、签名地址</small>
          </div>
          <div class="xd-node">
            <strong>安全、租户与文案</strong>
            <span class="xd-tag">Security</span><span class="xd-tag">MultiTenancy</span><span class="xd-tag">Localization</span><span class="xd-tag">Auditing</span>
            <small>JWT、授予缓存、出站策略、通行密钥；租户解析；区域与数据库译文；框架审计</small>
          </div>
          <div class="xd-node">
            <strong>引擎</strong>
            <span class="xd-tag">Scheduling</span><span class="xd-tag">Workflow</span><span class="xd-tag">AI</span><span class="xd-tag">Plugins</span>
            <small>作业调度、工作流引擎、AI 工具与知识库、进程外插件宿主</small>
          </div>
          <div class="xd-node">
            <strong>观测与协议</strong>
            <span class="xd-tag">Observability</span><span class="xd-tag">Protocols</span>
            <small>OpenTelemetry 与主机采样；HTTP、gRPC、MCP、CloudEvents、入站 Webhook</small>
          </div>
        </div>
      </div>

      <div class="xd-group">
        <div class="xd-group-title">BasicApp:* 应用节 · 宿主与各能力包的 Options 直接读取</div>
        <div class="xd-col">
          <div class="xd-node is-brand">
            <strong>宿主 Host</strong>
            <span class="xd-tag">Modules</span><span class="xd-tag">ApiDocs</span><span class="xd-tag">ForwardedHeaders</span><span class="xd-tag">Cors</span><span class="xd-tag">CloudEvents</span><span class="xd-tag">InboundWebhooks</span><span class="xd-tag">AI:Qdrant</span>
            <small>装配哪些模块与 Provider、映射哪些端点</small>
          </div>
          <div class="xd-node is-brand">
            <strong>Runtime</strong>
            <span class="xd-tag">Database</span><span class="xd-tag">Schema</span><span class="xd-tag">Seed</span><span class="xd-tag">DataProtection</span>
            <small>从库与 SQL 日志、表结构升级、种子、密钥环目录</small>
          </div>
          <div class="xd-node is-brand">
            <strong>身份与权限</strong>
            <span class="xd-tag">Auth</span><span class="xd-tag">Access</span>
            <small>Identity：令牌、锁定、验证码、第三方登录；Access：权限条件与访问策略</small>
          </div>
          <div class="xd-node is-brand">
            <strong>平台能力</strong>
            <span class="xd-tag">Auditing</span><span class="xd-tag">Files</span><span class="xd-tag">Notification</span><span class="xd-tag">Realtime</span><span class="xd-tag">OpenPlatform</span>
            <small>日志落库与保留、上传与签名地址、发件箱与 Telegram、SignalR、开放接口</small>
          </div>
          <div class="xd-node is-brand">
            <strong>可选模块</strong>
            <span class="xd-tag">Reporting</span><span class="xd-tag">Chat</span><span class="xd-tag">Workflow</span><span class="xd-tag">CodeGeneration</span><span class="xd-tag">AI</span><span class="xd-tag">Plugins</span>
            <small>报表取数上限、通话穿透服务器、催办间隔、代码生成、知识库向量库、插件包与签名</small>
          </div>
        </div>
      </div>
    </div>

    <div class="xd-layer ref-cfg-foot">
      <div class="xd-layer-label">ASP.NET Core<small>自带的键</small></div>
      <div class="xd-row">
        <div class="xd-node is-muted"><strong>Kestrel</strong><small>HTTP 9710、gRPC 9711 的监听地址</small></div>
        <div class="xd-node is-muted"><strong>Logging</strong><small>日志类别与级别</small></div>
        <div class="xd-node is-muted"><strong>AllowedHosts</strong><small>允许的 Host 请求头</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.ref-cfg {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 12px;
}

.ref-cfg .xd-node strong {
  margin-bottom: 4px;
}

.ref-cfg .xd-node small {
  margin-top: 4px;
}

.ref-cfg-foot {
  margin-top: 12px;
}
</style>
