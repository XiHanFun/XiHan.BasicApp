import { useRoute } from "vitepress";
import { defineComponent, nextTick, onMounted, watch } from "vue";

/**
 * 当前文章在侧栏里看不见时，把侧栏滚到能看见它的位置
 *
 * 侧栏全部展开、比一屏长得多，从搜索引擎或正文链接直接进到靠后的文章时，不滚就找不到自己在哪；
 * 只做滚动，不渲染内容
 */
export default defineComponent({
  name: "SidebarFollow",
  setup() {
    const route = useRoute();

    /** 找到当前条目，看不见才滚，滚到侧栏中间 */
    async function follow(): Promise<void> {
      // 等侧栏按新地址重算完高亮
      await nextTick();
      const sidebar = document.querySelector<HTMLElement>(".VPSidebar");
      const actives = sidebar?.querySelectorAll<HTMLElement>(".VPSidebarItem.is-active");
      const active = actives?.[actives.length - 1];
      if (!sidebar || !active) {
        return;
      }

      const view = sidebar.getBoundingClientRect();
      const item = active.getBoundingClientRect();
      // 已经看得见就不动，免得点侧栏时列表自己跳；上边留出被导航栏标题盖住的一段
      if (item.top >= view.top + 64 && item.bottom <= view.bottom) {
        return;
      }

      sidebar.scrollTop += item.top - view.top - (view.height - item.height) / 2;
    }

    onMounted(follow);
    watch(() => route.path, follow, { flush: "post" });
    return () => null;
  },
});
