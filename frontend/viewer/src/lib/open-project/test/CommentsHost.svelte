<script lang="ts">
  import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
  import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
  import CommentItem from '$lib/entry-editor/comments/CommentItem.svelte';
  import CommentPanel from '$lib/entry-editor/comments/CommentPanel.svelte';
  import CommentReplyInput from '$lib/entry-editor/comments/CommentReplyInput.svelte';
  import {initProjectContext} from '$project/project-context.svelte';

  const {comment}: {comment: IUserComment} = $props();
  const nothing = () => {};

  initProjectContext({
    api: {supportedFeatures: () => Promise.resolve({comments: true, commentWrite: true})} as unknown as IMiniLcmJsInvokable,
    projectName: 'test-project',
    projectCode: 'test-project',
  });
</script>

<CommentPanel canComment addingComment canResolve={false} loading={false} saving={false} threadViews={[]}
  onStartThread={nothing} onReply={nothing} onResolve={nothing} onStartEdit={nothing} onCancelEdit={nothing} onSaveEdit={nothing} />
<CommentReplyInput onSubmit={nothing} />
<CommentItem {comment} canEdit editing saving={false} onStartEdit={nothing} onCancelEdit={nothing} onSaveEdit={nothing} />
