<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Switch} from '$lib/components/ui/switch';
  import {ME, reviewLab, type LabRole} from './review-lab.svelte';

  const roles: {role: LabRole; label: string}[] = [
    {role: 'manager', label: `${ME.manager}, manager`},
    {role: 'ana', label: `${ME.ana}, needs approval`},
    {role: 'editor', label: `${ME.editor}, editor`},
  ];

  function become(role: LabRole) {
    reviewLab.lastDecision = undefined;
    reviewLab.role = role;
  }
</script>

<!-- Not part of the design: lets one person try every side of it -->
<div class="flex flex-wrap items-center gap-x-3 gap-y-1 border-b border-dashed bg-muted/50 px-2 py-1 text-xs" data-testid="lab-bar">
  <span class="text-muted-foreground">Experiment. You are</span>
  <div class="flex flex-wrap gap-1">
    {#each roles as {role, label} (role)}
      <Button size="xs" variant={reviewLab.role === role ? 'default' : 'outline'} aria-pressed={reviewLab.role === role}
        onclick={() => become(role)}>{label}</Button>
    {/each}
  </div>
  <label class="flex items-center gap-1.5">
    <Switch bind:checked={reviewLab.everyoneSees} />
    Everyone sees suggestions
  </label>
</div>
