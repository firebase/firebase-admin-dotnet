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

using Newtonsoft.Json;

namespace FirebaseAdmin.Messaging
{
    /// <summary>
    /// A registration's subscription to an FCM topic.
    /// </summary>
    public sealed class TopicSubscription
    {
        internal TopicSubscription() { }

        /// <summary>
        /// Gets the subscription resource name, if provided by the service.
        /// </summary>
        [JsonProperty("name")]
        public string Name { get; private set; }

        /// <summary>
        /// Gets the topic name.
        /// </summary>
        [JsonProperty("topicName")]
        public string TopicName { get; private set; }

        /// <summary>
        /// Gets the creation time as an RFC 3339 string, if provided by the service.
        /// </summary>
        [JsonProperty("createTime")]
        public string CreateTime { get; private set; }

        [JsonProperty("topic_name")]
        private string LegacyTopicName { set => this.TopicName = value; }

        [JsonProperty("create_time")]
        private string LegacyCreateTime { set => this.CreateTime = value; }
    }
}
