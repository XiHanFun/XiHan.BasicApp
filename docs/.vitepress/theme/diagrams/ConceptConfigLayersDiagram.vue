<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="左：宿主按从下到上的顺序读取配置，同一个键以后读到的为准；右：服务绑定可另从目录读取，远程配置中心要在宿主里另行接入，运行期要改的业务参数存在数据库里" :width="760" :min-width="610">
    <svg viewBox="0 0 760 330" role="img" aria-label="配置的来源分层与优先级">
      <defs>
        <marker id="ccl-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <text class="t2 bold" x="56" y="26">宿主读取的配置来源</text>

      <line class="l" x1="38" y1="284" x2="38" y2="44" marker-end="url(#ccl-a)" />
      <text class="t3 c" transform="translate(26 165) rotate(-90)">后读的覆盖先读的</text>

      <rect class="n" x="56" y="40" width="414" height="36" rx="6" />
      <text class="t2 bold" x="68" y="62">命令行参数</text>
      <text class="t3" x="250" y="62">--键=值，临时覆盖</text>

      <rect class="n-brand" x="56" y="82" width="414" height="36" rx="6" />
      <text class="t2 bold" x="68" y="104">环境变量</text>
      <text class="t3" x="250" y="104">双下划线分节；容器部署与密钥注入</text>

      <rect class="n-soft dash" x="56" y="124" width="414" height="36" rx="6" />
      <text class="t2 bold" x="68" y="146">用户机密</text>
      <text class="t3" x="250" y="146">只在 Development 读取</text>

      <rect class="n-soft dash" x="56" y="166" width="414" height="36" rx="6" />
      <text class="t2 bold" x="68" y="188">配置目录（可选）</text>
      <text class="t3" x="250" y="188">XIHAN_CONFIG_PATH，如 ConfigMap</text>

      <rect class="n" x="56" y="208" width="414" height="36" rx="6" />
      <text class="t2 bold" x="68" y="230">appsettings.{环境}.json</text>
      <text class="t3" x="250" y="230">按环境的差异</text>

      <rect class="n-gray" x="56" y="250" width="414" height="36" rx="6" />
      <text class="t2 bold" x="68" y="272">appsettings.json</text>
      <text class="t3" x="250" y="272">常用配置项、注释与缺省值</text>

      <!-- 右侧 -->
      <rect class="n-soft dash" x="490" y="40" width="260" height="66" rx="6" />
      <text class="t2 bold" x="502" y="60">服务绑定目录</text>
      <text class="t3 mono" x="502" y="78">SERVICE_BINDING_ROOT</text>
      <text class="t3" x="502" y="96">只补 XiHan:Bindings:*，配置里有同名即不读</text>

      <rect class="n-gray dash" x="490" y="118" width="260" height="66" rx="6" />
      <text class="t2 bold" x="502" y="138">Nacos 配置中心（可选）</text>
      <text class="t3" x="502" y="156">内置，配了地址才接入</text>
      <text class="t3" x="502" y="174">叠在全部本地来源之上</text>

      <rect class="n-green" x="490" y="196" width="260" height="90" rx="6" />
      <text class="t2 bold" x="502" y="216">系统设置（存在数据库里）</text>
      <text class="t3" x="502" y="236">参数、字典、业务编号规则</text>
      <text class="t3" x="502" y="254">租户的值覆盖平台的值</text>
      <text class="t3" x="502" y="272">界面上改，写入即让缓存失效</text>

      <text class="t3" x="56" y="314">左边的配置多数在启动时读一次，改了要重启实例；日志级别等少数随配置源变化生效</text>
    </svg>
  </DiagramFrame>
</template>
