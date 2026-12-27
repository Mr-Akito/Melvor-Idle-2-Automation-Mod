.text
.extern avrt_procs
.extern ensure_avrt_loaded

.macro AVRT_STUB idx, name
.globl \name
.def \name; .scl 2; .type 32; .endef
\name:
    movq avrt_procs + (\idx * 8)(%rip), %rax
    testq %rax, %rax
    jz 1f
    jmp *%rax
1:
    subq $0x88, %rsp
    movq %rcx, 0x20(%rsp)
    movq %rdx, 0x28(%rsp)
    movq %r8,  0x30(%rsp)
    movq %r9,  0x38(%rsp)
    movdqu %xmm0, 0x40(%rsp)
    movdqu %xmm1, 0x50(%rsp)
    movdqu %xmm2, 0x60(%rsp)
    movdqu %xmm3, 0x70(%rsp)
    call ensure_avrt_loaded
    movdqu 0x70(%rsp), %xmm3
    movdqu 0x60(%rsp), %xmm2
    movdqu 0x50(%rsp), %xmm1
    movdqu 0x40(%rsp), %xmm0
    movq 0x38(%rsp), %r9
    movq 0x30(%rsp), %r8
    movq 0x28(%rsp), %rdx
    movq 0x20(%rsp), %rcx
    addq $0x88, %rsp
    movq avrt_procs + (\idx * 8)(%rip), %rax
    testq %rax, %rax
    jz 2f
    jmp *%rax
2:
    xorl %eax, %eax
    ret
.endm

AVRT_STUB  0, AvCreateTaskIndex
AVRT_STUB  1, AvQuerySystemResponsiveness
AVRT_STUB  2, AvQueryTaskIndexValue
AVRT_STUB  3, AvRevertMmThreadCharacteristics
AVRT_STUB  4, AvRtCreateThreadOrderingGroup
AVRT_STUB  5, AvRtCreateThreadOrderingGroupExA
AVRT_STUB  6, AvRtCreateThreadOrderingGroupExW
AVRT_STUB  7, AvRtDeleteThreadOrderingGroup
AVRT_STUB  8, AvRtJoinThreadOrderingGroup
AVRT_STUB  9, AvRtLeaveThreadOrderingGroup
AVRT_STUB 10, AvRtWaitOnThreadOrderingGroup
AVRT_STUB 11, AvSetMmMaxThreadCharacteristicsA
AVRT_STUB 12, AvSetMmMaxThreadCharacteristicsW
AVRT_STUB 13, AvSetMmThreadCharacteristicsA
AVRT_STUB 14, AvSetMmThreadCharacteristicsW
AVRT_STUB 15, AvSetMmThreadPriority
AVRT_STUB 16, AvSetMultimediaMode
AVRT_STUB 17, AvTaskIndexYield
AVRT_STUB 18, AvTaskIndexYieldCancel
AVRT_STUB 19, AvThreadOpenTaskIndex
