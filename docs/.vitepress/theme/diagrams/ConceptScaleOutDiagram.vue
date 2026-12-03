<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="水平扩展后，每个实例都是同一个镜像、同一份配置，本身不保存要跨请求共享的状态；数据、缓存、跨实例消息、文件与密钥都放在各实例共用的外部存储里，协调（选主、抢任务、升级锁）落在数据库上" :min-width="610">
    <svg viewBox="0 0 760 380" role="img" aria-label="多实例部署时外置的共享状态">
      <defs>
        <marker id="cso-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="cso-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 负载均衡 -->
      <rect class="n-soft" x="270" y="10" width="220" height="46" rx="8" />
      <text class="t bold c" x="380" y="30">负载均衡 / 反向代理</text>
      <text class="t3 c" x="380" y="47">接口任意分发，/hubs/ 粘滞</text>

      <line class="l-brand" x1="330" y1="56" x2="140" y2="94" marker-end="url(#cso-ab)" />
      <line class="l-brand" x1="380" y1="56" x2="380" y2="94" marker-end="url(#cso-ab)" />
      <line class="l-brand" x1="430" y1="56" x2="620" y2="94" marker-end="url(#cso-ab)" />

      <!-- 实例 -->
      <rect class="n-brand" x="40" y="96" width="200" height="70" rx="8" />
      <text class="t bold c" x="140" y="118">实例 1</text>
      <text class="t3 c" x="140" y="137">同一镜像、同一份配置</text>
      <text class="t3 c" x="140" y="154">令牌与签名地址密钥一致</text>

      <rect class="n-brand" x="280" y="96" width="200" height="70" rx="8" />
      <text class="t bold c" x="380" y="118">实例 2</text>
      <text class="t3 c" x="380" y="137">进程内只留可丢的缓存</text>
      <text class="t3 c" x="380" y="154">调度节点 ID 各不相同</text>

      <rect class="n-brand" x="520" y="96" width="200" height="70" rx="8" />
      <text class="t bold c" x="620" y="118">实例 3</text>
      <text class="t3 c" x="620" y="137">随时可以增减或替换</text>
      <text class="t3 c" x="620" y="154">就绪探针通过才接流量</text>

      <line class="l" x1="140" y1="166" x2="140" y2="204" marker-end="url(#cso-a)" />
      <line class="l" x1="380" y1="166" x2="380" y2="204" marker-end="url(#cso-a)" />
      <line class="l" x1="620" y1="166" x2="620" y2="204" marker-end="url(#cso-a)" />

      <!-- 共享状态 -->
      <rect class="zone" x="10" y="206" width="740" height="164" rx="10" />
      <text class="t2 bold" x="24" y="226">外置的共享状态</text>

      <rect class="n-green" x="20" y="236" width="136" height="124" rx="6" />
      <text class="t2 bold c" x="88" y="256">数据库主库</text>
      <text class="t3" x="30" y="278">业务数据</text>
      <text class="t3" x="30" y="296">调度触发器与租约</text>
      <text class="t3" x="30" y="314">表结构升级锁</text>
      <text class="t3" x="30" y="332">工作流实例锁</text>
      <text class="t3" x="30" y="350">开放平台签名密钥</text>

      <rect class="n-soft dash" x="166" y="236" width="136" height="124" rx="6" />
      <text class="t2 bold c" x="234" y="256">从库（可选）</text>
      <text class="t3" x="176" y="278">只读操作读这里</text>
      <text class="t3" x="176" y="296">复制有延迟</text>
      <text class="t3" x="176" y="314">决定授权的读</text>
      <text class="t3" x="176" y="332">钉在主库</text>
      <line class="l dash" x1="156" y1="268" x2="164" y2="268" marker-end="url(#cso-a)" />

      <rect class="n-warn" x="312" y="236" width="136" height="124" rx="6" />
      <text class="t2 bold c" x="380" y="256">Redis</text>
      <text class="t3" x="322" y="278">共享缓存</text>
      <text class="t3" x="322" y="296">会话门禁缓存</text>
      <text class="t3" x="322" y="314">验证码、登录节流</text>
      <text class="t3" x="322" y="332">第三方登录 state</text>
      <text class="t3" x="322" y="350">SignalR 背板</text>

      <rect class="n-purple" x="458" y="236" width="136" height="124" rx="6" />
      <text class="t2 bold c" x="526" y="256">消息代理</text>
      <text class="t3" x="468" y="278">RabbitMQ 或</text>
      <text class="t3" x="468" y="296">Redis Streams</text>
      <text class="t3" x="468" y="314">发件箱派发</text>
      <text class="t3" x="468" y="332">广播到每个实例</text>

      <rect class="n-gray" x="604" y="236" width="136" height="124" rx="6" />
      <text class="t2 bold c" x="672" y="256">共享存储</text>
      <text class="t3" x="614" y="278">上传的文件</text>
      <text class="t3" x="614" y="296">共享目录或 S3</text>
      <text class="t3" x="614" y="314">数据保护密钥目录</text>
      <text class="t3" x="614" y="332">框架文件系统存储</text>
    </svg>
  </DiagramFrame>
</template>
