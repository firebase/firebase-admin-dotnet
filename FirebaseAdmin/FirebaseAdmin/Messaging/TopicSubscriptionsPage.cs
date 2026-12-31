// Copyright 2026 Google LLC
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using System.Collections.Generic;

namespace FirebaseAdmin.Messaging
{
    /// <summary>
    /// A page of topic subscriptions for a registration.
    /// </summary>
    public sealed class TopicSubscriptionsPage
    {
        internal TopicSubscriptionsPage(IReadOnlyList<TopicSubscription> topicSubscriptions, string nextPageToken)
        {
            this.TopicSubscriptions = topicSubscriptions;
            this.NextPageToken = nextPageToken;
        }

        /// <summary>
        /// Gets the subscriptions in this page, which may be empty.
        /// </summary>
        public IReadOnlyList<TopicSubscription> TopicSubscriptions { get; }

        /// <summary>
        /// Gets the token for the next page, or null if there are no more pages.
        /// </summary>
        public string NextPageToken { get; }
    }
}
