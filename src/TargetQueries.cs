using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ItemDrawer
{
	// Only queries still on this thread's call stack, not a cache of past answers. Another
	// mod can ask MayTarget from MayHaveValidInventorySlot and come back to the same pair
	// through our MayTarget postfix and Gestures.Takes (see Choose). No threads need to
	// race: both Harmony postfixes can form this cycle on the main thread alone.
	internal static class TargetQueries
	{
		struct Pair : IEquatable<Pair>
		{
			readonly GameItem source, target;
			public Pair(GameItem source, GameItem target) { this.source = source; this.target = target; }
			public bool Equals(Pair other)
			{
				return ReferenceEquals(source, other.source) && ReferenceEquals(target, other.target);
			}
			public override bool Equals(object other) { return other is Pair && Equals((Pair)other); }
			public override int GetHashCode()
			{
				unchecked
				{
					return (ReferenceEquals(source, null) ? 0 : RuntimeHelpers.GetHashCode(source)) * 397
						^ (ReferenceEquals(target, null) ? 0 : RuntimeHelpers.GetHashCode(target));
				}
			}
		}

		[ThreadStatic] static HashSet<Pair> active;

		public static bool Contains(GameItem source, GameItem target)
		{
			return active != null && active.Contains(new Pair(source, target));
		}

		public static bool Enter(GameItem source, GameItem target)
		{
			if (active == null) active = new HashSet<Pair>();
			return active.Add(new Pair(source, target));
		}

		public static void Leave(GameItem source, GameItem target)
		{
			active.Remove(new Pair(source, target));
		}
	}
}
