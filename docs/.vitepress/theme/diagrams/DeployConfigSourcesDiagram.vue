<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="宿主的配置来源按加入顺序叠加，同一个键以更靠下的来源为准；资源绑定不是配置源，它从合成后的配置里读 XiHan:Bindings，同名时整个盖掉 Service Binding 目录里的那一份" :min-width="660">
    <div class="dcs">
      <div class="dcs-main">
        <div class="dcs-hint">从上到下依次加入，后加入的覆盖先加入的</div>
        <div class="xd-layer">
          <div class="xd-layer-label">主机<small>最先</small></div>
          <div class="xd-row">
            <div class="xd-node is-muted"><strong>DOTNET_ / ASPNETCORE_ 前缀的环境变量</strong><small>主机级配置，如 ASPNETCORE_ENVIRONMENT 决定环境名</small></div>
          </div>
        </div>
        <div class="xd-layer">
          <div class="xd-layer-label">文件<small>发布目录</small></div>
          <div class="xd-row">
            <div class="xd-node"><strong>appsettings.<wbr>json</strong><small>写出常用配置项与缺省值</small></div>
            <div class="xd-node"><strong>appsettings.<wbr>{环境}.<wbr>json</strong><small>开发机读 Development 那份</small></div>
          </div>
        </div>
        <div class="xd-layer">
          <div class="xd-layer-label">挂载目录<small>可选</small></div>
          <div class="xd-row">
            <div class="xd-node"><strong>XIHAN_CONFIG_PATH 下的 *.json</strong><small>框架在 AddXiHan 时插到 appsettings 之后；文件改了会重载</small><small>Nacos 连接、模块开关、Redis 与消息代理、转发头与跨域读得比它早，不能放这里</small></div>
          </div>
        </div>
        <div class="xd-layer">
          <div class="xd-layer-label">开发机<small>仅 Development</small></div>
          <div class="xd-row">
            <div class="xd-node"><strong>用户机密</strong><small>dotnet user-secrets，宿主工程带 UserSecretsId</small></div>
          </div>
        </div>
        <div class="xd-layer">
          <div class="xd-layer-label">进程<small>部署常用</small></div>
          <div class="xd-row">
            <div class="xd-node is-brand"><strong>环境变量</strong><small>键里的 : 写成 __，如 XiHan__<wbr>Bindings__<wbr>db__<wbr>value</small></div>
            <div class="xd-node is-brand"><strong>命令行参数</strong><small>--键=值</small></div>
          </div>
        </div>
        <div class="xd-layer">
          <div class="xd-layer-label">配置中心<small>配了才有</small></div>
          <div class="xd-row">
            <div class="xd-node is-warn"><strong>Nacos</strong><small>配了 ServerAddresses 或绑定 nacos 才加入，排在最后、覆盖上面全部；在读模块开关与 AddXiHan 之前加入</small></div>
          </div>
        </div>
      </div>

      <div class="xd-group">
        <div class="xd-group-title">资源绑定 · 不是配置源</div>
        <div class="xd-col">
          <div class="xd-node"><strong>SERVICE_BINDING_ROOT 目录</strong><small>每个子目录一个绑定，如 db/type、db/uri</small></div>
          <div class="xd-arrow is-down" />
          <div class="xd-node is-brand"><strong>XiHan:Bindings:&lt;名&gt;</strong><small>从左侧合成后的配置里读，同名时整个覆盖目录里的</small></div>
          <div class="xd-arrow is-down" />
          <div class="xd-node"><strong>AddXiHan 解析</strong><small>特性按绑定名取用 db、cache、queue；nacos 在加入配置中心时先读一次</small></div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.dcs {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 220px;
  gap: 16px;
  align-items: start;
}

.dcs-hint {
  margin-bottom: 8px;
  color: var(--vp-c-text-2);
  font-size: 12px;
}
</style>
