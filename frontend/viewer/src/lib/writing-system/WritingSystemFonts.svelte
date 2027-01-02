<script lang="ts">
  import {useWritingSystemService} from '$project/data';
  import {measureLineHeight, writingSystemFontCss} from './writing-system-fonts';

  const writingSystemService = useWritingSystemService();
  const css = $derived(writingSystemFontCss(writingSystemService.allWritingSystems(), measureLineHeight));

  $effect(() => {
    if (!css) return;
    const style = document.createElement('style');
    style.dataset.writingSystemFonts = '';
    // Not {@html}: the names in it come from project data
    style.textContent = css;
    document.head.append(style);
    return () => style.remove();
  });
</script>
