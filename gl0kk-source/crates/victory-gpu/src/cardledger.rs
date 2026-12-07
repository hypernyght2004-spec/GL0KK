//! What card memory of ours is for, as [`crate::hwrt`] names it.
//!
//! A stand-in for VIctory-MA's card ledger (GPL-3.0), which counts the card
//! memory each kind takes: hardware ray tracing came from there with its
//! calls into the ledger, and keeps them, so a ledger can be put in later
//! without touching it. Here the calls say what a piece of memory is for and
//! count nothing; `hwrt`'s own report line has its structures' memory.

use windows::Win32::Graphics::Direct3D12::{ID3D12Device, ID3D12Heap, ID3D12Resource};

/// Kinds of card memory the ray-tracing structures' code makes.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum Kind {
    /// A built structure.
    AccelStructure,
    /// Scratch memory of builds.
    RtScratch,
    /// Build memory kept for later builds.
    RtLeaseSpare,
    /// Other memory on the card only.
    OtherLocal,
    /// Memory the CPU sees too.
    Shared,
}

/// `resource`, just made on `device`, is memory of `kind`.
pub(crate) fn made(_device: &ID3D12Device, _resource: &ID3D12Resource, _kind: Kind) {}

/// `object`, made before, is memory of `kind` from now on.
pub(crate) fn retag(_object: &impl windows::core::Interface, _kind: Kind) {}

/// `heap`, just made, holds memory of `kind` (structures placed in it).
pub(crate) fn heap(_heap: &ID3D12Heap, _kind: Kind) {}
