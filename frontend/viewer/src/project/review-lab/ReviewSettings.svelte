<script lang="ts">
  import ResponsiveDialog from '$lib/components/responsive-dialog/responsive-dialog.svelte';
  import * as Select from '$lib/components/ui/select';
  import {Switch} from '$lib/components/ui/switch';
  import {reviewLab, type LabRule} from './review-lab.svelte';

  let {open = $bindable(false)}: {open: boolean} = $props();
  const rules: Record<LabRule, string> = {live: 'Go live', approval: 'Need approval'};
</script>

<ResponsiveDialog bind:open title="Review settings">
  <section>
    <h3 class="font-medium">Whose changes need approval?</h3>
    <p class="text-sm text-muted-foreground">Changes that go live can still be reviewed afterwards. Work that is waiting now stays waiting.</p>
    <ul class="mt-2 divide-y">
      {#each reviewLab.members as member (member.name)}
        <li class="flex items-center justify-between gap-4 py-2">
          <span id="rule-{member.name}">{member.name}</span>
          <Select.Root type="single" bind:value={member.rule}>
            <Select.Trigger class="w-40" aria-labelledby="rule-{member.name}">{rules[member.rule]}</Select.Trigger>
            <Select.Content>
              {#each Object.entries(rules) as [rule, label] (rule)}
                <Select.Item value={rule} {label}>{label}</Select.Item>
              {/each}
            </Select.Content>
          </Select.Root>
        </li>
      {/each}
    </ul>
  </section>
  <section class="mt-4 space-y-3">
    <h3 class="font-medium">Live changes nobody has reviewed yet</h3>
    <label class="flex items-center justify-between gap-4"><span>Keep them out of FieldWorks</span><Switch bind:checked={reviewLab.flexWaits} /></label>
    <label class="flex items-center justify-between gap-4"><span>Keep them out of the API</span><Switch bind:checked={reviewLab.apiWaits} /></label>
    <p class="text-sm text-muted-foreground">Suggestions never reach FieldWorks or the API.</p>
  </section>
</ResponsiveDialog>
