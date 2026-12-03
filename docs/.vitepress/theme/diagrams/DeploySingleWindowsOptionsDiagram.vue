<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="Windows 上的三种跑法：IIS 进程内托管是唯一的正式做法；注册成 Windows 服务要先改宿主代码；在命令行里直接运行只用于试跑。IIS 下由两个站点分别托管前端与后端" :min-width="640">
    <div class="xd-row">
      <div class="xd-node is-green">
        <strong>IIS 进程内托管</strong>
        <small>ASP.NET Core 模块 V2 把宿主加载进应用池进程 <code>w3wp.exe</code></small>
        <span class="xd-tag is-brand">正式环境用这个</span>
        <span class="xd-tag">发布产物自带 web.config</span>
        <span class="xd-tag">不读 Kestrel 节</span>
      </div>
      <div class="xd-node is-danger">
        <strong>Windows 服务</strong>
        <small>宿主没有接入 Windows 服务的生命周期</small>
        <span class="xd-tag">要先改代码</span>
        <span class="xd-tag">缺 UseWindowsService</span>
      </div>
      <div class="xd-node is-muted">
        <strong>命令行直接运行</strong>
        <small><code>dotnet XiHan.BasicApp.Host.dll</code>，Kestrel 监听 9710 / 9711</small>
        <span class="xd-tag">只用于试跑</span>
        <span class="xd-tag">关窗口即停</span>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-group">
      <div class="xd-group-title">IIS 的站点布局</div>
      <div class="xd-row">
        <div class="xd-node">
          <strong>前端站点</strong>
          <small>静态文件 <code>dist/</code>；与后端不同源时配跨域</small>
        </div>
        <div class="xd-arrow is-brand" />
        <div class="xd-node is-brand">
          <strong>后端站点</strong>
          <small>应用池「无托管代码」、常驻、预加载；开 WebSocket 协议</small>
        </div>
        <div class="xd-arrow" />
        <div class="xd-node">
          <strong>库与数据目录</strong>
          <small>配置目录 <code>XIHAN_CONFIG_PATH</code>、<code>data\</code> 下的文件与密钥</small>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>
